using System.Collections.ObjectModel;
using System.Windows;
using Bakko.App.Helpers;
using Bakko.Core;
using Bakko.Core.Backup;
using Bakko.Core.Models;
using Bakko.Core.Scheduling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bakko.App.ViewModels;

public partial class JobsViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    public ObservableCollection<JobItemViewModel> Jobs { get; } = [];

    [ObservableProperty] private JobItemViewModel? _selectedJob;
    [ObservableProperty] private JobEditorViewModel? _editor;
    [ObservableProperty] private bool _hasNoJobs;

    public JobsViewModel(MainViewModel main)
    {
        _main = main;
        Load();
    }

    internal List<ServerConnection> Servers { get; private set; } = [];

    private void Load(long? selectId = null)
    {
        Servers = AppServices.Database.GetServers();
        var names = Servers.ToDictionary(s => s.Id, s => s.Name);

        Jobs.Clear();
        foreach (var job in AppServices.Database.GetJobs())
            Jobs.Add(new JobItemViewModel(job, names.GetValueOrDefault(job.ServerId, "?")));

        HasNoJobs = Jobs.Count == 0;
        if (selectId is not null)
            SelectedJob = Jobs.FirstOrDefault(j => j.Model.Id == selectId);
    }

    partial void OnSelectedJobChanged(JobItemViewModel? value)
    {
        if (value is not null)
            Editor = new JobEditorViewModel(value.Model, Servers, this);
    }

    [RelayCommand]
    private void New()
    {
        if (Servers.Count == 0)
        {
            if (MessageBox.Show("Antes de criar uma rotina, cadastre um servidor PostgreSQL.\n\nIr para Servidores agora?",
                    "Bakko", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
                _main.Navigate(Pages.Servers);
            return;
        }

        SelectedJob = null;
        var destination = AppServices.Database.GetSetting(SettingKeys.DefaultDestination);
        Editor = new JobEditorViewModel(new BackupJob
        {
            Name = "",
            ServerId = Servers[0].Id,
            Destination = string.IsNullOrWhiteSpace(destination) ? BakkoPaths.DefaultBackupDirectory : destination,
        }, Servers, this);
    }

    internal void OnSaved(long id, string message)
    {
        SelectedJob = null;
        Load(id);
        Editor?.SetStatus(true, message);
    }

    internal void OnDeleted()
    {
        Editor = null;
        Load();
    }
}

/// <summary>Cartão de uma rotina na lista, com o botão "Executar agora".</summary>
public partial class JobItemViewModel : ObservableObject
{
    [ObservableProperty] private BackupJob _model;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunNowCommand))]
    private bool _isRunning;

    [ObservableProperty] private string? _progressText;

    public JobItemViewModel(BackupJob job, string serverName)
    {
        _model = job;
        ServerName = serverName;
    }

    public string ServerName { get; }
    public string Name => Model.Name;
    public string ScheduleText => Schedule.Describe(Model);

    public string NextRunText =>
        !Model.Enabled ? "Rotina desativada"
        : Model.ScheduleType == ScheduleType.Manual ? "Execução manual"
        : Model.NextRunUtc is { } n ? $"Próxima: {Formatting.Friendly(n)}"
        : "Aguardando o serviço agendar";

    public string LastRunText => Model.LastRunUtc is { } l ? $"Última: {Formatting.Friendly(l)}" : "Nunca executada";

    public string StatusKind => Model.LastStatus switch
    {
        JobStatus.Success => "ok",
        JobStatus.Failed => "fail",
        JobStatus.Partial => "warn",
        _ => "none",
    };

    public string StatusText => !Model.Enabled ? "Desativada" : Model.LastStatus ?? "Nova";

    partial void OnModelChanged(BackupJob value) => OnPropertyChanged(string.Empty);

    /// <summary>Backups manuais em andamento (para avisar antes de sair do app).</summary>
    public static int RunningCount { get; private set; }

    private bool CanRunNow() => !IsRunning;

    [RelayCommand(CanExecute = nameof(CanRunNow))]
    private async Task RunNowAsync()
    {
        IsRunning = true;
        RunningCount++;
        ProgressText = "Iniciando...";
        var progress = new Progress<string>(message => ProgressText = message);
        var job = Model;

        try
        {
            var result = await Task.Run(() => AppServices.Engine.RunJobAsync(job, BackupEngine.TriggerManual, progress));
            ProgressText = result.Success
                ? $"Concluído: {result.Succeeded} banco(s) copiado(s)."
                : $"{result.Failed} falha(s). Veja os detalhes no Histórico.";
        }
        catch (Exception ex)
        {
            ProgressText = ex.Message;
        }
        finally
        {
            IsRunning = false;
            RunningCount--;
            if (AppServices.Database.GetJob(job.Id) is { } updated)
                Model = updated;
        }
    }
}
