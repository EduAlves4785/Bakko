using System.Diagnostics;
using Bakko.Core.Data;
using Bakko.Core.Models;
using Bakko.Core.Scheduling;
using Bakko.Core.Security;

namespace Bakko.Core.Backup;

public sealed record JobRunResult(int Succeeded, int Failed, IReadOnlyList<BackupRun> Runs)
{
    public bool Success => Failed == 0 && Succeeded > 0;
}

/// <summary>Executa uma rotina: um pg_dump por banco, depois aplica a retenção.</summary>
public sealed class BackupEngine(BakkoDatabase db)
{
    public const string TriggerScheduled = "Agendado";
    public const string TriggerManual = "Manual";

    public async Task<JobRunResult> RunJobAsync(
        BackupJob job, string trigger, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var runs = new List<BackupRun>();
        BakkoLog.Info($"Rotina '{job.Name}' iniciada ({trigger}).");

        try
        {
            var server = db.GetServer(job.ServerId)
                ?? throw new InvalidOperationException("O servidor desta rotina não existe mais.");
            var password = SecretProtector.Unprotect(server.PasswordEncrypted);
            var binDir = PgTools.FindBinDirectory(db.GetSetting(SettingKeys.PgBinPath))
                ?? throw new InvalidOperationException(
                    "pg_dump não encontrado. Informe a pasta bin do PostgreSQL em Configurações.");

            progress?.Report("Listando bancos...");
            IReadOnlyList<string> databases = job.AllDatabases
                ? await PostgresClient.ListDatabasesAsync(server, password, ct)
                : job.DatabaseList;

            if (databases.Count == 0)
                throw new InvalidOperationException("Nenhum banco de dados para copiar.");

            for (var i = 0; i < databases.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report($"Copiando {databases[i]} ({i + 1}/{databases.Count})...");
                runs.Add(await DumpAsync(job, server, password, binDir, databases[i], trigger, ct));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Falha antes de chegar nos bancos (servidor, senha, pg_dump...): registra uma linha no histórico.
            var now = DateTime.UtcNow;
            var run = new BackupRun
            {
                JobId = job.Id, JobName = job.Name, DatabaseName = "—", StartedUtc = now, FinishedUtc = now,
                Status = RunStatus.Failed, Message = ex.Message, TriggerKind = trigger,
            };
            run.Id = db.InsertRun(run);
            runs.Add(run);
            BakkoLog.Error($"Rotina '{job.Name}' falhou", ex);
        }

        var ok = runs.Count(r => r.Status == RunStatus.Success);
        var failed = runs.Count - ok;
        var status = failed == 0 ? JobStatus.Success : ok == 0 ? JobStatus.Failed : JobStatus.Partial;

        var finished = DateTime.UtcNow;
        db.UpdateJobRunState(job.Id, finished, status, job.Enabled ? Schedule.NextOccurrenceUtc(job, finished) : null);
        BakkoLog.Info($"Rotina '{job.Name}' terminou: {ok} ok, {failed} falha(s).");

        return new JobRunResult(ok, failed, runs);
    }

    private async Task<BackupRun> DumpAsync(
        BackupJob job, ServerConnection server, string password, string binDir,
        string database, string trigger, CancellationToken ct)
    {
        var run = new BackupRun
        {
            JobId = job.Id, JobName = job.Name, DatabaseName = database,
            StartedUtc = DateTime.UtcNow, Status = RunStatus.Running, TriggerKind = trigger,
        };
        run.Id = db.InsertRun(run);

        string? partialPath = null;
        try
        {
            var folder = Path.Combine(job.Destination, SafeName(server.Name), SafeName(database));
            Directory.CreateDirectory(folder);

            var extension = FileExtension(job);
            var finalPath = Path.Combine(folder, $"{SafeName(database)}_{DateTime.Now:yyyyMMdd_HHmmss}{extension}");
            partialPath = finalPath + ".partial";

            var stderr = await RunPgDumpAsync(job, server, password, binDir, database, partialPath, ct);

            File.Move(partialPath, finalPath, overwrite: true);
            partialPath = null;

            run.Status = RunStatus.Success;
            run.FilePath = finalPath;
            run.SizeBytes = new FileInfo(finalPath).Length;
            run.Message = string.IsNullOrWhiteSpace(stderr) ? null : stderr.Trim();

            ApplyRetention(folder, SafeName(database), extension, job.RetentionCount);
        }
        catch (OperationCanceledException)
        {
            run.Status = RunStatus.Failed;
            run.Message = "Cancelado.";
            Finish(run);
            throw;
        }
        catch (Exception ex)
        {
            run.Status = RunStatus.Failed;
            run.Message = ex.Message;
            BakkoLog.Error($"Backup de '{database}' falhou", ex);
        }
        finally
        {
            if (partialPath is not null)
                TryDelete(partialPath);
        }

        Finish(run);
        return run;
    }

    private void Finish(BackupRun run)
    {
        run.FinishedUtc = DateTime.UtcNow;
        db.FinishRun(run);
    }

    private static async Task<string> RunPgDumpAsync(
        BackupJob job, ServerConnection server, string password, string binDir,
        string database, string outputFile, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(Path.Combine(binDir, PgTools.DumpExe))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };

        psi.ArgumentList.Add($"--host={server.Host}");
        psi.ArgumentList.Add($"--port={server.Port}");
        psi.ArgumentList.Add($"--username={server.Username}");
        psi.ArgumentList.Add("--no-password");
        psi.ArgumentList.Add(job.Format == BackupFormat.Custom ? "--format=custom" : "--format=plain");
        psi.ArgumentList.Add($"--compress={Math.Clamp(job.CompressionLevel, 0, 9)}");
        psi.ArgumentList.Add($"--file={outputFile}");
        psi.ArgumentList.Add(database);

        // Senha via variável de ambiente do processo filho: não aparece na linha de comando.
        psi.Environment["PGPASSWORD"] = password;
        psi.Environment["PGCONNECT_TIMEOUT"] = "15";
        psi.Environment["PGAPPNAME"] = "Bakko";

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Não foi possível iniciar o pg_dump.");
        var stderrTask = process.StandardError.ReadToEndAsync(CancellationToken.None);
        var stdoutTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);

        try
        {
            await process.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { /* já terminou */ }
            throw;
        }

        var stderr = await stderrTask;
        await stdoutTask;

        if (process.ExitCode != 0)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(stderr)
                ? $"pg_dump terminou com código {process.ExitCode}."
                : stderr.Trim());

        return stderr;
    }

    public static string FileExtension(BackupJob job) =>
        job.Format == BackupFormat.Custom ? ".dump"
        : job.CompressionLevel > 0 ? ".sql.gz"
        : ".sql";

    private static void ApplyRetention(string folder, string prefix, string extension, int keep)
    {
        if (keep <= 0) return;

        var old = new DirectoryInfo(folder)
            .GetFiles($"{prefix}_*")
            .Where(f => f.Name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(f => f.Name) // o nome contém o timestamp yyyyMMdd_HHmmss
            .Skip(keep);

        foreach (var file in old)
        {
            if (TryDelete(file.FullName))
                BakkoLog.Info($"Retenção: removido {file.FullName}");
        }
    }

    private static string SafeName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return string.IsNullOrEmpty(safe) ? "_" : safe;
    }

    private static bool TryDelete(string path)
    {
        try { File.Delete(path); return true; }
        catch { return false; }
    }
}
