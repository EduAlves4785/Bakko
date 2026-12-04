using System.IO;
using System.ServiceProcess;
using Bakko.App.Helpers;
using Bakko.Core;
using Bakko.Core.Backup;
using Bakko.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace Bakko.App.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    [ObservableProperty] private string _pgBinPath;
    [ObservableProperty] private string _pgStatus = "";
    [ObservableProperty] private bool _pgFound;
    [ObservableProperty] private string _defaultDestination;
    [ObservableProperty] private string? _settingsMessage;

    [ObservableProperty] private string _serviceStatusText = "";
    [ObservableProperty] private string _serviceKind = "none";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartService))]
    private bool _isServiceInstalled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartService))]
    private bool _isServiceRunning;

    public bool CanStartService => IsServiceInstalled && !IsServiceRunning;
    [ObservableProperty] private string? _serviceMessage;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallServiceCommand), nameof(UninstallServiceCommand),
        nameof(StartServiceCommand), nameof(StopServiceCommand))]
    private bool _isServiceBusy;

    public SettingsViewModel()
    {
        var db = AppServices.Database;
        _pgBinPath = db.GetSetting(SettingKeys.PgBinPath) ?? "";
        _defaultDestination = db.GetSetting(SettingKeys.DefaultDestination) ?? BakkoPaths.DefaultBackupDirectory;
        RefreshPg();
        RefreshService();
    }

    public string DataDirectory => BakkoPaths.DataDirectory;
    public bool ServiceExeAvailable => ServiceManager.ServiceExePath is not null;

    // ---------- PostgreSQL ----------

    partial void OnPgBinPathChanged(string value) => RefreshPg();

    private void RefreshPg()
    {
        var configured = string.IsNullOrWhiteSpace(PgBinPath) ? null : PgBinPath.Trim();
        var dir = PgTools.FindBinDirectory(configured);

        PgFound = dir is not null;
        if (dir is null)
        {
            PgStatus = configured is null
                ? "pg_dump não encontrado. Instale o PostgreSQL ou informe a pasta bin."
                : "Esta pasta não contém o pg_dump.exe.";
            return;
        }

        var version = PgTools.GetDumpVersion(dir) ?? "pg_dump";
        PgStatus = configured is null ? $"Detectado automaticamente: {version} em {dir}" : $"{version} em {dir}";
    }

    [RelayCommand]
    private void BrowsePg()
    {
        var dialog = new OpenFolderDialog { Title = "Pasta bin do PostgreSQL (onde fica o pg_dump.exe)" };
        if (Directory.Exists(PgBinPath)) dialog.InitialDirectory = PgBinPath;
        if (dialog.ShowDialog() == true)
            PgBinPath = dialog.FolderName;
    }

    [RelayCommand]
    private void UseAutoDetect() => PgBinPath = "";

    [RelayCommand]
    private void BrowseDestination()
    {
        var dialog = new OpenFolderDialog { Title = "Pasta padrão para novos backups" };
        if (Directory.Exists(DefaultDestination)) dialog.InitialDirectory = DefaultDestination;
        if (dialog.ShowDialog() == true)
            DefaultDestination = dialog.FolderName;
    }

    [RelayCommand]
    private void SaveSettings()
    {
        var path = PgBinPath.Trim();
        if (path.Length > 0 && !PgFound)
        {
            SettingsMessage = "A pasta informada não contém o pg_dump.exe.";
            return;
        }

        var db = AppServices.Database;
        db.SetSetting(SettingKeys.PgBinPath, path.Length == 0 ? null : path);
        db.SetSetting(SettingKeys.DefaultDestination, DefaultDestination.Trim());
        SettingsMessage = "Configurações salvas.";
    }

    // ---------- Serviço ----------

    [RelayCommand]
    private void RefreshService()
    {
        var status = ServiceManager.GetStatus();
        ServiceStatusText = ServiceManager.Describe(status);
        IsServiceInstalled = status is not null;
        IsServiceRunning = status == ServiceControllerStatus.Running;
        ServiceKind = status switch
        {
            ServiceControllerStatus.Running => "ok",
            null => "fail",
            _ => "warn",
        };
    }

    private bool CanManageService() => !IsServiceBusy;

    [RelayCommand(CanExecute = nameof(CanManageService))]
    private Task InstallServiceAsync() => RunServiceActionAsync(ServiceManager.InstallAsync, "Serviço instalado e iniciado.");

    [RelayCommand(CanExecute = nameof(CanManageService))]
    private Task UninstallServiceAsync() => RunServiceActionAsync(ServiceManager.UninstallAsync, "Serviço removido.");

    [RelayCommand(CanExecute = nameof(CanManageService))]
    private Task StartServiceAsync() => RunServiceActionAsync(ServiceManager.StartAsync, "Serviço iniciado.");

    [RelayCommand(CanExecute = nameof(CanManageService))]
    private Task StopServiceAsync() => RunServiceActionAsync(ServiceManager.StopAsync, "Serviço parado.");

    private async Task RunServiceActionAsync(Func<Task<bool>> action, string successMessage)
    {
        IsServiceBusy = true;
        ServiceMessage = "Aguardando permissão de administrador...";
        try
        {
            var ok = await action();
            ServiceMessage = ok ? successMessage : "A operação não foi concluída (permissão negada ou erro).";
        }
        catch (Exception ex)
        {
            ServiceMessage = ex.Message;
        }
        finally
        {
            IsServiceBusy = false;
            RefreshService();
        }
    }

    // ---------- Pastas ----------

    [RelayCommand] private void OpenDataFolder() => Shell.OpenFolder(BakkoPaths.DataDirectory);
    [RelayCommand] private void OpenLogsFolder() => Shell.OpenFolder(BakkoPaths.LogsDirectory);
}
