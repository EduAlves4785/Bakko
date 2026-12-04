using Bakko.Core;
using Bakko.Core.Backup;
using Bakko.Core.Data;
using Bakko.Core.Models;
using Bakko.Core.Scheduling;

namespace Bakko.Service;

/// <summary>
/// A cada 20 segundos lê as rotinas no SQLite e executa as que venceram.
/// O app grava a configuração; o serviço só lê e executa, então não há comunicação direta entre os dois.
/// </summary>
public sealed class SchedulerWorker(BakkoDatabase db, BackupEngine engine, ILogger<SchedulerWorker> logger) : BackgroundService
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(20);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        BakkoPaths.EnsureCreated();
        db.Initialize();
        db.MarkInterruptedRuns();
        BakkoLog.Info("Serviço Bakko iniciado.");

        using var timer = new PeriodicTimer(TickInterval);
        try
        {
            do
            {
                try
                {
                    await TickAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Erro no agendador");
                    BakkoLog.Error("Erro no agendador", ex);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Parada normal do serviço.
        }

        BakkoLog.Info("Serviço Bakko parado.");
    }

    private async Task TickAsync(CancellationToken ct)
    {
        var jobs = db.GetJobs().Where(j => j.Enabled && j.ScheduleType != ScheduleType.Manual);

        foreach (var job in jobs)
        {
            ct.ThrowIfCancellationRequested();
            var now = DateTime.UtcNow;

            if (job.NextRunUtc is null)
            {
                db.SetJobNextRun(job.Id, Schedule.NextOccurrenceUtc(job, now));
                continue;
            }

            if (job.NextRunUtc > now)
                continue;

            // Se o computador ficou desligado e várias execuções foram perdidas, roda uma só
            // e o motor recalcula a próxima a partir de agora.
            await engine.RunJobAsync(job, BackupEngine.TriggerScheduled, null, ct);
        }
    }
}
