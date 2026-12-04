using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using Bakko.App.Helpers;
using Bakko.Core.Backup;
using Bakko.Core.Models;
using Bakko.Core.Scheduling;
using Bakko.Core.Security;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace Bakko.App.ViewModels;

public partial class SelectableItem : ObservableObject
{
    public SelectableItem(string label, int value = 0, bool isSelected = false)
    {
        Label = label;
        Value = value;
        _isSelected = isSelected;
    }

    public string Label { get; }
    public int Value { get; }

    [ObservableProperty] private bool _isSelected;
}

public partial class JobEditorViewModel : ObservableObject
{
    private readonly BackupJob _original;
    private readonly JobsViewModel _owner;

    public IReadOnlyList<ServerConnection> Servers { get; }

    public IReadOnlyList<Option<ScheduleType>> ScheduleTypes { get; } =
    [
        new(ScheduleType.Daily, "Todos os dias"),
        new(ScheduleType.Weekly, "Em dias da semana específicos"),
        new(ScheduleType.Interval, "A cada X horas"),
        new(ScheduleType.Manual, "Somente manual"),
    ];

    public IReadOnlyList<Option<BackupFormat>> Formats { get; } =
    [
        new(BackupFormat.Custom, "Personalizado (.dump) — recomendado"),
        new(BackupFormat.Plain, "Script SQL (.sql)"),
    ];

    public ObservableCollection<SelectableItem> Databases { get; } = [];
    public ObservableCollection<SelectableItem> Days { get; } = [];

    [ObservableProperty] private string _name;
    [ObservableProperty] private ServerConnection? _selectedServer;
    [ObservableProperty] private bool _enabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDatabaseList))]
    private bool _allDatabases;

    [ObservableProperty] private string _destination;
    [ObservableProperty] private BackupFormat _format;
    [ObservableProperty] private int _compressionLevel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowTime), nameof(ShowDays), nameof(ShowInterval))]
    private ScheduleType _scheduleType;

    [ObservableProperty] private string _scheduleTime;
    [ObservableProperty] private string _intervalHours;
    [ObservableProperty] private string _retentionCount;
    [ObservableProperty] private string _schedulePreview = "";
    [ObservableProperty] private string? _databasesMessage;
    [ObservableProperty] private string? _statusMessage;
    [ObservableProperty] private bool _statusOk;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadDatabasesCommand))]
    private bool _isLoadingDatabases;

    public JobEditorViewModel(BackupJob job, IReadOnlyList<ServerConnection> servers, JobsViewModel owner)
    {
        _original = job;
        _owner = owner;
        Servers = servers;

        _name = job.Name;
        _selectedServer = servers.FirstOrDefault(s => s.Id == job.ServerId);
        _enabled = job.Enabled;
        _allDatabases = job.AllDatabases;
        _destination = job.Destination;
        _format = job.Format;
        _compressionLevel = job.CompressionLevel;
        _scheduleType = job.ScheduleType;
        _scheduleTime = job.ScheduleTime;
        _intervalHours = job.IntervalHours.ToString();
        _retentionCount = job.RetentionCount.ToString();

        if (!job.AllDatabases)
            foreach (var name in job.DatabaseList)
                Databases.Add(new SelectableItem(name, isSelected: true));

        var selectedDays = Schedule.ParseDays(job.ScheduleDays);
        for (var d = 0; d < 7; d++)
        {
            var item = new SelectableItem(Schedule.ShortDayNames[d], d, selectedDays.Contains(d));
            item.PropertyChanged += (_, _) => UpdatePreview();
            Days.Add(item);
        }

        PropertyChanged += OnAnyPropertyChanged;
        UpdatePreview();
    }

    public bool IsNew => _original.Id == 0;
    public string Title => IsNew ? "Nova rotina de backup" : "Editar rotina";
    public bool ShowDatabaseList => !AllDatabases;
    public bool ShowTime => ScheduleType is ScheduleType.Daily or ScheduleType.Weekly;
    public bool ShowDays => ScheduleType == ScheduleType.Weekly;
    public bool ShowInterval => ScheduleType == ScheduleType.Interval;

    public void SetStatus(bool ok, string message)
    {
        StatusOk = ok;
        StatusMessage = message;
    }

    private static readonly HashSet<string> PreviewInputs =
        [nameof(ScheduleType), nameof(ScheduleTime), nameof(IntervalHours), nameof(Enabled)];

    private void OnAnyPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not null && PreviewInputs.Contains(e.PropertyName))
            UpdatePreview();
    }

    private void UpdatePreview()
    {
        var job = BuildJob();
        if (!job.Enabled)
        {
            SchedulePreview = "Rotina desativada: não será executada automaticamente.";
            return;
        }

        if (job.ScheduleType == ScheduleType.Manual)
        {
            SchedulePreview = "Só roda quando você clicar em \"Executar agora\".";
            return;
        }

        var next = Schedule.NextOccurrenceUtc(job, DateTime.UtcNow);
        SchedulePreview = next is null
            ? "Complete o agendamento (horário no formato HH:mm e ao menos um dia)."
            : $"{Schedule.Describe(job)} · próxima execução: {Formatting.Friendly(next.Value)}";
    }

    private BackupJob BuildJob()
    {
        var time = Schedule.TryParseTime(ScheduleTime, out var h, out var m) ? $"{h:00}:{m:00}" : ScheduleTime.Trim();

        return new BackupJob
        {
            Id = _original.Id,
            Name = Name.Trim(),
            ServerId = SelectedServer?.Id ?? 0,
            Databases = AllDatabases ? "*" : string.Join(",", Databases.Where(d => d.IsSelected).Select(d => d.Label)),
            Destination = Destination.Trim(),
            Format = Format,
            CompressionLevel = CompressionLevel,
            ScheduleType = ScheduleType,
            ScheduleTime = time,
            ScheduleDays = string.Join(",", Days.Where(d => d.IsSelected).Select(d => d.Value)),
            IntervalHours = int.TryParse(IntervalHours, out var hours) ? hours : 0,
            RetentionCount = int.TryParse(RetentionCount, out var keep) ? keep : -1,
            Enabled = Enabled,
            LastRunUtc = _original.LastRunUtc,
            LastStatus = _original.LastStatus,
        };
    }

    private string? Validate(BackupJob job)
    {
        if (job.Name.Length == 0) return "Dê um nome para a rotina.";
        if (job.ServerId == 0) return "Escolha o servidor.";
        if (!job.AllDatabases && job.DatabaseList.Count == 0)
            return "Selecione ao menos um banco, ou marque \"Copiar todos os bancos\".";
        if (job.Destination.Length == 0) return "Escolha a pasta de destino.";
        if (!Path.IsPathFullyQualified(job.Destination)) return "A pasta de destino precisa ser um caminho completo (ex.: D:\\Backups).";
        if (job.ScheduleType is ScheduleType.Daily or ScheduleType.Weekly && !Schedule.TryParseTime(job.ScheduleTime, out _, out _))
            return "Horário inválido. Use o formato HH:mm, por exemplo 23:30.";
        if (job.ScheduleType == ScheduleType.Weekly && Schedule.ParseDays(job.ScheduleDays).Length == 0)
            return "Selecione ao menos um dia da semana.";
        if (job.ScheduleType == ScheduleType.Interval && job.IntervalHours is < 1 or > 23)
            return "O intervalo deve ser entre 1 e 23 horas.";
        if (job.RetentionCount < 0) return "Informe quantos backups manter (0 = manter todos).";
        return null;
    }

    private bool CanLoadDatabases() => !IsLoadingDatabases;

    [RelayCommand(CanExecute = nameof(CanLoadDatabases))]
    private async Task LoadDatabasesAsync()
    {
        if (SelectedServer is null)
        {
            DatabasesMessage = "Escolha o servidor primeiro.";
            return;
        }

        IsLoadingDatabases = true;
        DatabasesMessage = "Consultando o servidor...";
        try
        {
            var server = SelectedServer;
            var names = await PostgresClient.ListDatabasesAsync(server, SecretProtector.Unprotect(server.PasswordEncrypted));
            var selected = Databases.Where(d => d.IsSelected).Select(d => d.Label).ToHashSet(StringComparer.Ordinal);

            Databases.Clear();
            foreach (var name in names)
                Databases.Add(new SelectableItem(name, isSelected: selected.Contains(name)));

            DatabasesMessage = names.Count == 0 ? "Nenhum banco encontrado." : null;
        }
        catch (Exception ex)
        {
            DatabasesMessage = $"Não foi possível listar os bancos: {ex.Message}";
        }
        finally
        {
            IsLoadingDatabases = false;
        }
    }

    partial void OnSelectedServerChanged(ServerConnection? value)
    {
        // Os bancos listados eram do servidor anterior.
        Databases.Clear();
        DatabasesMessage = null;
    }

    [RelayCommand]
    private void BrowseDestination()
    {
        var dialog = new OpenFolderDialog { Title = "Pasta onde os backups serão gravados" };
        if (Directory.Exists(Destination))
            dialog.InitialDirectory = Destination;

        if (dialog.ShowDialog() == true)
            Destination = dialog.FolderName;
    }

    [RelayCommand]
    private void Save()
    {
        var job = BuildJob();
        if (Validate(job) is { } error)
        {
            SetStatus(false, error);
            return;
        }

        job.NextRunUtc = job.Enabled ? Schedule.NextOccurrenceUtc(job, DateTime.UtcNow) : null;
        var id = AppServices.Database.SaveJob(job);
        _owner.OnSaved(id, IsNew ? "Rotina criada." : "Rotina salva.");
    }

    [RelayCommand]
    private void Delete()
    {
        if (IsNew) return;

        if (MessageBox.Show($"Excluir a rotina \"{_original.Name}\"?\n\nOs arquivos de backup já gerados continuam no disco.",
                "Bakko", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        AppServices.Database.DeleteJob(_original.Id);
        _owner.OnDeleted();
    }
}
