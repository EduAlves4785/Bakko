using Bakko.App.Helpers;
using Bakko.Core.Models;
using CommunityToolkit.Mvvm.Input;

namespace Bakko.App.ViewModels;

/// <summary>Uma execução (um banco) formatada para exibição.</summary>
public sealed partial class RunRow(BackupRun run)
{
    public BackupRun Run => run;

    public string StatusKind => run.Status switch
    {
        RunStatus.Success => "ok",
        RunStatus.Failed => "fail",
        _ => "running",
    };

    public string StatusText => run.Status switch
    {
        RunStatus.Success => "Sucesso",
        RunStatus.Failed => "Falhou",
        _ => "Executando",
    };

    public string JobName => run.JobName;
    public string DatabaseName => run.DatabaseName;
    public string TriggerKind => run.TriggerKind;
    public string Message => run.Message ?? "";
    public string? FilePath => run.FilePath;
    public string StartedText => run.StartedUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss");
    public string StartedFriendly => Formatting.Friendly(run.StartedUtc);
    public string DurationText => run.FinishedUtc is { } f ? Formatting.Duration(f - run.StartedUtc) : "—";
    public string SizeText => run.SizeBytes is { } s ? Formatting.Bytes(s) : "—";
    public bool HasFile => !string.IsNullOrEmpty(run.FilePath);

    [RelayCommand]
    private void OpenFolder()
    {
        if (run.FilePath is not null)
            Shell.RevealFile(run.FilePath);
    }
}
