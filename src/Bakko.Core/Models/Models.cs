namespace Bakko.Core.Models;

public sealed class ServerConnection
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5432;
    public string Username { get; set; } = "postgres";
    public string? PasswordEncrypted { get; set; }
    public string MaintenanceDatabase { get; set; } = "postgres";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public string Endpoint => $"{Username}@{Host}:{Port}";
}

public enum ScheduleType
{
    Manual = 0,
    Daily = 1,
    Weekly = 2,
    Interval = 3,
}

public enum BackupFormat
{
    /// <summary>pg_dump -Fc: comprimido e permite restauração seletiva com pg_restore.</summary>
    Custom = 0,

    /// <summary>pg_dump -Fp: script SQL legível (opcionalmente .gz).</summary>
    Plain = 1,
}

public sealed class BackupJob
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public long ServerId { get; set; }

    /// <summary>"*" para todos os bancos, ou nomes separados por vírgula.</summary>
    public string Databases { get; set; } = "*";

    public string Destination { get; set; } = "";
    public BackupFormat Format { get; set; } = BackupFormat.Custom;
    public int CompressionLevel { get; set; } = 6;

    public ScheduleType ScheduleType { get; set; } = ScheduleType.Daily;

    /// <summary>Horário no formato HH:mm (usado em Diário e Semanal).</summary>
    public string ScheduleTime { get; set; } = "23:00";

    /// <summary>Dias da semana (0 = domingo … 6 = sábado), separados por vírgula.</summary>
    public string ScheduleDays { get; set; } = "1,2,3,4,5";

    public int IntervalHours { get; set; } = 6;

    /// <summary>Quantos arquivos manter por banco. 0 = manter todos.</summary>
    public int RetentionCount { get; set; } = 7;

    public bool Enabled { get; set; } = true;
    public DateTime? NextRunUtc { get; set; }
    public DateTime? LastRunUtc { get; set; }
    public string? LastStatus { get; set; }

    public bool AllDatabases => Databases.Trim() == "*";

    public IReadOnlyList<string> DatabaseList =>
        Databases.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

public static class JobStatus
{
    public const string Success = "Sucesso";
    public const string Partial = "Parcial";
    public const string Failed = "Falhou";
}

public enum RunStatus
{
    Running = 0,
    Success = 1,
    Failed = 2,
}

public sealed class BackupRun
{
    public long Id { get; set; }
    public long JobId { get; set; }
    public string JobName { get; set; } = "";
    public string DatabaseName { get; set; } = "";
    public DateTime StartedUtc { get; set; }
    public DateTime? FinishedUtc { get; set; }
    public RunStatus Status { get; set; }
    public long? SizeBytes { get; set; }
    public string? FilePath { get; set; }
    public string? Message { get; set; }

    /// <summary>"Agendado" ou "Manual".</summary>
    public string TriggerKind { get; set; } = "";
}

public static class SettingKeys
{
    public const string PgBinPath = "PgBinPath";
    public const string DefaultDestination = "DefaultDestination";
}
