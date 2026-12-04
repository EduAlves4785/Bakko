using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bakko.App.ViewModels;

public static class Pages
{
    public const string Dashboard = "dashboard";
    public const string Servers = "servers";
    public const string Jobs = "jobs";
    public const string History = "history";
    public const string Settings = "settings";
}

public partial class MainViewModel : ObservableObject
{
    [ObservableProperty]
    private ObservableObject _currentPage;

    [ObservableProperty]
    private string _currentKey = Pages.Dashboard;

    public string Version { get; } =
        "v" + (typeof(MainViewModel).Assembly.GetName().Version?.ToString(3) ?? "0.1.0");

    public MainViewModel()
    {
        _currentPage = new DashboardViewModel(this);
    }

    [RelayCommand]
    public void Navigate(string key)
    {
        CurrentPage = key switch
        {
            Pages.Servers => new ServersViewModel(),
            Pages.Jobs => new JobsViewModel(this),
            Pages.History => new HistoryViewModel(),
            Pages.Settings => new SettingsViewModel(),
            _ => new DashboardViewModel(this),
        };
        CurrentKey = key;
    }
}
