using System.ServiceProcess;
using Bakko.App.Helpers;
using Bakko.Core.Backup;
using Bakko.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bakko.App.ViewModels;

public partial class DashboardViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    [ObservableProperty] private int _serverCount;
    [ObservableProperty] private int _activeJobCount;
    [ObservableProperty] private int _totalJobCount;
    [ObservableProperty] private int _successLast7Days;
    [ObservableProperty] private int _failedLast7Days;
    [ObservableProperty] private string _totalSizeLast7Days = "—";
    [ObservableProperty] private string _nextRunText = "—";
    [ObservableProperty] private string _nextRunJob = "Nenhuma rotina agendada";
    [ObservableProperty] private bool _pgDumpMissing;
    [ObservableProperty] private bool _serviceNotRunning;
    [ObservableProperty] private string _serviceStatusText = "";
    [ObservableProperty] private bool _hasNoRuns;
    [ObservableProperty] private bool _isEmpty;

    public List<RunRow> RecentRuns { get; private set; } = [];

    public DashboardViewModel(MainViewModel main)
    {
        _main = main;
        Refresh();
    }

    [RelayCommand]
    private void Refresh()
    {
        var db = AppServices.Database;
        var servers = db.GetServers();
        var jobs = db.GetJobs();
        var runs = db.GetRunsSince(DateTime.UtcNow.AddDays(-7));

        ServerCount = servers.Count;
        TotalJobCount = jobs.Count;
        ActiveJobCount = jobs.Count(j => j.Enabled);
        SuccessLast7Days = runs.Count(r => r.Status == RunStatus.Success);
        FailedLast7Days = runs.Count(r => r.Status == RunStatus.Failed);
        TotalSizeLast7Days = Formatting.Bytes(runs.Sum(r => r.SizeBytes ?? 0));
        IsEmpty = servers.Count == 0;

        var next = jobs
            .Where(j => j.Enabled && j.ScheduleType != ScheduleType.Manual && j.NextRunUtc is not null)
            .MinBy(j => j.NextRunUtc);
        NextRunText = next?.NextRunUtc is { } n ? Formatting.Friendly(n) : "—";
        NextRunJob = next?.Name ?? "Nenhuma rotina agendada";

        PgDumpMissing = PgTools.FindBinDirectory(db.GetSetting(SettingKeys.PgBinPath)) is null;

        var status = ServiceManager.GetStatus();
        ServiceStatusText = ServiceManager.Describe(status);
        ServiceNotRunning = status != ServiceControllerStatus.Running && jobs.Any(j => j.Enabled && j.ScheduleType != ScheduleType.Manual);

        RecentRuns = db.GetRuns(8).Select(r => new RunRow(r)).ToList();
        HasNoRuns = RecentRuns.Count == 0;
        OnPropertyChanged(nameof(RecentRuns));
    }

    [RelayCommand] private void GoToServers() => _main.Navigate(Pages.Servers);
    [RelayCommand] private void GoToJobs() => _main.Navigate(Pages.Jobs);
    [RelayCommand] private void GoToHistory() => _main.Navigate(Pages.History);
    [RelayCommand] private void GoToSettings() => _main.Navigate(Pages.Settings);
}
