using System.Data;
using System.Globalization;
using Bakko.Core.Models;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Bakko.Core.Data;

/// <summary>RepositÃ³rio SQLite com as configuraÃ§Ãµes, rotinas e histÃ³rico do Bakko.</summary>
public sealed class BakkoDatabase
{
    private readonly string _connectionString;

    static BakkoDatabase()
    {
        SqlMapper.AddTypeHandler(new UtcDateTimeHandler());
    }

    public BakkoDatabase(string? path = null)
    {
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path ?? BakkoPaths.DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            DefaultTimeout = 30,
        }.ToString();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        connection.Execute("PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 10000;");
        return connection;
    }

    public void Initialize()
    {
        using var c = Open();
        c.Execute("PRAGMA journal_mode = WAL;");
        c.Execute("""
            CREATE TABLE IF NOT EXISTS servers (
                Id                  INTEGER PRIMARY KEY AUTOINCREMENT,
                Name                TEXT    NOT NULL,
                Host                TEXT    NOT NULL,
                Port                INTEGER NOT NULL,
                Username            TEXT    NOT NULL,
                PasswordEncrypted   TEXT,
                MaintenanceDatabase TEXT    NOT NULL DEFAULT 'postgres',
                CreatedAt           TEXT    NOT NULL
            );

            CREATE TABLE IF NOT EXISTS jobs (
                Id               INTEGER PRIMARY KEY AUTOINCREMENT,
                Name             TEXT    NOT NULL,
                ServerId         INTEGER NOT NULL REFERENCES servers(Id) ON DELETE CASCADE,
                Databases        TEXT    NOT NULL DEFAULT '*',
                Destination      TEXT    NOT NULL,
                Format           INTEGER NOT NULL DEFAULT 0,
                CompressionLevel INTEGER NOT NULL DEFAULT 6,
                ScheduleType     INTEGER NOT NULL DEFAULT 1,
                ScheduleTime     TEXT    NOT NULL DEFAULT '23:00',
                ScheduleDays     TEXT    NOT NULL DEFAULT '1,2,3,4,5',
                IntervalHours    INTEGER NOT NULL DEFAULT 6,
                RetentionCount   INTEGER NOT NULL DEFAULT 7,
                Enabled          INTEGER NOT NULL DEFAULT 1,
                NextRunUtc       TEXT,
                LastRunUtc       TEXT,
                LastStatus       TEXT
            );

            CREATE TABLE IF NOT EXISTS runs (
                Id           INTEGER PRIMARY KEY AUTOINCREMENT,
                JobId        INTEGER NOT NULL,
                JobName      TEXT    NOT NULL,
                DatabaseName TEXT    NOT NULL,
                StartedUtc   TEXT    NOT NULL,
                FinishedUtc  TEXT,
                Status       INTEGER NOT NULL,
                SizeBytes    INTEGER,
                FilePath     TEXT,
                Message      TEXT,
                TriggerKind  TEXT    NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_runs_started ON runs (StartedUtc DESC);

            CREATE TABLE IF NOT EXISTS settings (
                Key   TEXT PRIMARY KEY,
                Value TEXT
            );
            """);
    }

    // ---------- Servidores ----------

    public List<ServerConnection> GetServers()
    {
        using var c = Open();
        return c.Query<ServerConnection>("SELECT * FROM servers ORDER BY Name COLLATE NOCASE").AsList();
    }

    public ServerConnection? GetServer(long id)
    {
        using var c = Open();
        return c.QuerySingleOrDefault<ServerConnection>("SELECT * FROM servers WHERE Id = @id", new { id });
    }

    public long SaveServer(ServerConnection s)
    {
        using var c = Open();
        if (s.Id == 0)
        {
            return c.ExecuteScalar<long>("""
                INSERT INTO servers (Name, Host, Port, Username, PasswordEncrypted, MaintenanceDatabase, CreatedAt)
                VALUES (@Name, @Host, @Port, @Username, @PasswordEncrypted, @MaintenanceDatabase, @CreatedAt);
                SELECT last_insert_rowid();
                """, s);
        }

        c.Execute("""
            UPDATE servers SET Name = @Name, Host = @Host, Port = @Port, Username = @Username,
                PasswordEncrypted = @PasswordEncrypted, MaintenanceDatabase = @MaintenanceDatabase
            WHERE Id = @Id
            """, s);
        return s.Id;
    }

    public void DeleteServer(long id)
    {
        using var c = Open();
        c.Execute("DELETE FROM servers WHERE Id = @id", new { id });
    }

    public int CountJobsForServer(long serverId)
    {
        using var c = Open();
        return c.ExecuteScalar<int>("SELECT COUNT(*) FROM jobs WHERE ServerId = @serverId", new { serverId });
    }

    // ---------- Rotinas ----------

    public List<BackupJob> GetJobs()
    {
        using var c = Open();
        return c.Query<BackupJob>("SELECT * FROM jobs ORDER BY Name COLLATE NOCASE").AsList();
    }

    public BackupJob? GetJob(long id)
    {
        using var c = Open();
        return c.QuerySingleOrDefault<BackupJob>("SELECT * FROM jobs WHERE Id = @id", new { id });
    }

    /// <summary>Salva a configuraÃ§Ã£o da rotina. NÃ£o altera LastRunUtc / LastStatus, que sÃ£o do motor.</summary>
    public long SaveJob(BackupJob j)
    {
        using var c = Open();
        if (j.Id == 0)
        {
            return c.ExecuteScalar<long>("""
                INSERT INTO jobs (Name, ServerId, Databases, Destination, Format, CompressionLevel, ScheduleType,
                                  ScheduleTime, ScheduleDays, IntervalHours, RetentionCount, Enabled, NextRunUtc)
                VALUES (@Name, @ServerId, @Databases, @Destination, @Format, @CompressionLevel, @ScheduleType,
                        @ScheduleTime, @ScheduleDays, @IntervalHours, @RetentionCount, @Enabled, @NextRunUtc);
                SELECT last_insert_rowid();
                """, j);
        }

        c.Execute("""
            UPDATE jobs SET Name = @Name, ServerId = @ServerId, Databases = @Databases, Destination = @Destination,
                Format = @Format, CompressionLevel = @CompressionLevel, ScheduleType = @ScheduleType,
                ScheduleTime = @ScheduleTime, ScheduleDays = @ScheduleDays, IntervalHours = @IntervalHours,
                RetentionCount = @RetentionCount, Enabled = @Enabled, NextRunUtc = @NextRunUtc
            WHERE Id = @Id
            """, j);
        return j.Id;
    }

    public void DeleteJob(long id)
    {
        using var c = Open();
        c.Execute("DELETE FROM jobs WHERE Id = @id", new { id });
    }

    public void SetJobNextRun(long id, DateTime? nextRunUtc)
    {
        using var c = Open();
        c.Execute("UPDATE jobs SET NextRunUtc = @nextRunUtc WHERE Id = @id", new { id, nextRunUtc });
    }

    public void UpdateJobRunState(long id, DateTime lastRunUtc, string status, DateTime? nextRunUtc)
    {
        using var c = Open();
        c.Execute(
            "UPDATE jobs SET LastRunUtc = @lastRunUtc, LastStatus = @status, NextRunUtc = @nextRunUtc WHERE Id = @id",
            new { id, lastRunUtc, status, nextRunUtc });
    }

    // ---------- ExecuÃ§Ãµes ----------

    public long InsertRun(BackupRun r)
    {
        using var c = Open();
        return c.ExecuteScalar<long>("""
            INSERT INTO runs (JobId, JobName, DatabaseName, StartedUtc, FinishedUtc, Status, SizeBytes, FilePath, Message, TriggerKind)
            VALUES (@JobId, @JobName, @DatabaseName, @StartedUtc, @FinishedUtc, @Status, @SizeBytes, @FilePath, @Message, @TriggerKind);
            SELECT last_insert_rowid();
            """, r);
    }

    public void FinishRun(BackupRun r)
    {
        using var c = Open();
        c.Execute("""
            UPDATE runs SET FinishedUtc = @FinishedUtc, Status = @Status, SizeBytes = @SizeBytes,
                FilePath = @FilePath, Message = @Message
            WHERE Id = @Id
            """, r);
    }

    public List<BackupRun> GetRuns(int limit = 500)
    {
        using var c = Open();
        return c.Query<BackupRun>("SELECT * FROM runs ORDER BY StartedUtc DESC, Id DESC LIMIT @limit", new { limit }).AsList();
    }

    public List<BackupRun> GetRunsSince(DateTime sinceUtc)
    {
        using var c = Open();
        return c.Query<BackupRun>("SELECT * FROM runs WHERE StartedUtc >= @sinceUtc ORDER BY StartedUtc DESC, Id DESC", new { sinceUtc }).AsList();
    }

    /// <summary>ExecuÃ§Ãµes que ficaram "em andamento" porque o processo caiu.</summary>
    public void MarkInterruptedRuns()
    {
        using var c = Open();
        c.Execute(
            "UPDATE runs SET Status = @failed, FinishedUtc = @now, Message = 'ExecuÃ§Ã£o interrompida (o processo foi encerrado).' WHERE Status = @running",
            new { failed = RunStatus.Failed, running = RunStatus.Running, now = DateTime.UtcNow });
    }

    // ---------- ConfiguraÃ§Ãµes ----------

    public string? GetSetting(string key)
    {
        using var c = Open();
        return c.ExecuteScalar<string?>("SELECT Value FROM settings WHERE Key = @key", new { key });
    }

    public void SetSetting(string key, string? value)
    {
        using var c = Open();
        c.Execute(
            "INSERT INTO settings (Key, Value) VALUES (@key, @value) ON CONFLICT(Key) DO UPDATE SET Value = excluded.Value",
            new { key, value });
    }

    /// <summary>
    /// Todas as datas do Bakko sÃ£o UTC. O Microsoft.Data.Sqlite grava DateTime como
    /// "yyyy-MM-dd HH:mm:ss.FFFFFFF" (ordenÃ¡vel como texto, sem marcador de fuso),
    /// entÃ£o na leitura o valor Ã© tratado como UTC.
    /// </summary>
    private sealed class UtcDateTimeHandler : SqlMapper.TypeHandler<DateTime>
    {
        public override void SetValue(IDbDataParameter parameter, DateTime value) =>
            parameter.Value = value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value;

        public override DateTime Parse(object value) =>
            DateTime.Parse((string)value, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
    }
}
