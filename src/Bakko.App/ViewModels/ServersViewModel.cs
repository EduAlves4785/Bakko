using System.Collections.ObjectModel;
using System.Windows;
using Bakko.Core.Backup;
using Bakko.Core.Models;
using Bakko.Core.Security;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bakko.App.ViewModels;

public partial class ServersViewModel : ObservableObject
{
    public ObservableCollection<ServerConnection> Servers { get; } = [];

    [ObservableProperty] private ServerConnection? _selectedServer;
    [ObservableProperty] private ServerEditorViewModel? _editor;
    [ObservableProperty] private bool _hasNoServers;

    public ServersViewModel()
    {
        Load();
        if (Servers.Count == 0)
            New();
    }

    private void Load(long? selectId = null)
    {
        Servers.Clear();
        foreach (var s in AppServices.Database.GetServers())
            Servers.Add(s);

        HasNoServers = Servers.Count == 0;
        if (selectId is not null)
            SelectedServer = Servers.FirstOrDefault(s => s.Id == selectId);
    }

    partial void OnSelectedServerChanged(ServerConnection? value)
    {
        if (value is not null)
            Editor = new ServerEditorViewModel(value, this);
    }

    [RelayCommand]
    private void New()
    {
        SelectedServer = null;
        Editor = new ServerEditorViewModel(new ServerConnection { Name = "" }, this);
    }

    internal void OnSaved(long id)
    {
        SelectedServer = null;
        Load(id);
        Editor?.SetStatus(true, "Servidor salvo.");
    }

    internal void OnDeleted()
    {
        Editor = null;
        Load();
    }
}

public partial class ServerEditorViewModel : ObservableObject
{
    private readonly ServerConnection _original;
    private readonly ServersViewModel _owner;

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _host;
    [ObservableProperty] private string _port;
    [ObservableProperty] private string _username;
    [ObservableProperty] private string _password = "";
    [ObservableProperty] private string _maintenanceDatabase;
    [ObservableProperty] private string? _statusMessage;
    [ObservableProperty] private bool _statusOk;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TestCommand), nameof(SaveCommand))]
    private bool _isBusy;

    public ServerEditorViewModel(ServerConnection server, ServersViewModel owner)
    {
        _original = server;
        _owner = owner;
        _name = server.Name;
        _host = server.Host;
        _port = server.Port.ToString();
        _username = server.Username;
        _maintenanceDatabase = server.MaintenanceDatabase;
    }

    public bool IsNew => _original.Id == 0;
    public string Title => IsNew ? "Novo servidor" : "Editar servidor";
    public string PasswordHint => IsNew || string.IsNullOrEmpty(_original.PasswordEncrypted)
        ? "A senha é criptografada com a proteção de dados do Windows."
        : "Deixe em branco para manter a senha atual.";

    public void SetStatus(bool ok, string message)
    {
        StatusOk = ok;
        StatusMessage = message;
    }

    private string EffectivePassword =>
        Password.Length > 0 ? Password : SecretProtector.Unprotect(_original.PasswordEncrypted);

    private string? Validate(out ServerConnection model)
    {
        model = new ServerConnection
        {
            Id = _original.Id,
            Name = Name.Trim(),
            Host = Host.Trim(),
            Username = Username.Trim(),
            MaintenanceDatabase = string.IsNullOrWhiteSpace(MaintenanceDatabase) ? "postgres" : MaintenanceDatabase.Trim(),
            PasswordEncrypted = _original.PasswordEncrypted,
            CreatedAt = _original.CreatedAt,
        };

        if (!int.TryParse(Port, out var port) || port is < 1 or > 65535)
            return "Porta inválida (use um número entre 1 e 65535).";
        model.Port = port;

        if (model.Host.Length == 0) return "Informe o endereço do servidor.";
        if (model.Username.Length == 0) return "Informe o usuário.";
        if (model.Name.Length == 0) model.Name = $"{model.Host}:{model.Port}";
        return null;
    }

    private bool CanAct() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanAct))]
    private async Task TestAsync()
    {
        if (Validate(out var model) is { } error)
        {
            SetStatus(false, error);
            return;
        }

        IsBusy = true;
        SetStatus(true, "Conectando...");
        try
        {
            var version = await PostgresClient.TestAsync(model, EffectivePassword);
            var databases = await PostgresClient.ListDatabasesAsync(model, EffectivePassword);
            SetStatus(true, $"Conectado! PostgreSQL {version} · {databases.Count} banco(s) encontrado(s).");
        }
        catch (Exception ex)
        {
            SetStatus(false, $"Falha na conexão: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanAct))]
    private void Save()
    {
        if (Validate(out var model) is { } error)
        {
            SetStatus(false, error);
            return;
        }

        if (Password.Length > 0)
            model.PasswordEncrypted = SecretProtector.Protect(Password);

        var id = AppServices.Database.SaveServer(model);
        _owner.OnSaved(id);
    }

    [RelayCommand]
    private void Delete()
    {
        if (IsNew) return;

        var jobs = AppServices.Database.CountJobsForServer(_original.Id);
        var message = jobs > 0
            ? $"Excluir o servidor \"{_original.Name}\"?\n\n{jobs} rotina(s) de backup deste servidor também serão excluídas. Os arquivos de backup já gerados continuam no disco."
            : $"Excluir o servidor \"{_original.Name}\"?";

        if (MessageBox.Show(message, "Bakko", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        AppServices.Database.DeleteServer(_original.Id);
        _owner.OnDeleted();
    }
}
