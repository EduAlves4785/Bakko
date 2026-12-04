using System.Collections.ObjectModel;
using Bakko.App.Helpers;
using Bakko.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bakko.App.ViewModels;

public partial class HistoryViewModel : ObservableObject
{
    private List<RunRow> _all = [];

    public ObservableCollection<RunRow> Runs { get; } = [];

    public IReadOnlyList<Option<string>> StatusFilters { get; } =
    [
        new("all", "Todos os status"),
        new("ok", "Sucesso"),
        new("fail", "Falhou"),
        new("running", "Executando"),
    ];

    /// <summary>"all" ou um RunRow.StatusKind.</summary>
    [ObservableProperty] private string _statusFilter = "all";
    [ObservableProperty] private RunRow? _selectedRun;
    [ObservableProperty] private string _summary = "";

    public HistoryViewModel() => Refresh();

    partial void OnStatusFilterChanged(string value) => ApplyFilter();

    [RelayCommand]
    private void Refresh()
    {
        _all = AppServices.Database.GetRuns(1000).Select(r => new RunRow(r)).ToList();
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        Runs.Clear();
        foreach (var row in _all.Where(r => StatusFilter == "all" || r.StatusKind == StatusFilter))
            Runs.Add(row);

        Summary = Runs.Count == 1 ? "1 execução" : $"{Runs.Count} execuções";
    }
}
