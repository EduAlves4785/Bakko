using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.ServiceProcess;
using System.Text;

namespace Bakko.App.Helpers;

/// <summary>Instala, inicia e para o serviço do Windows "Bakko" (pede elevação via UAC).</summary>
public static class ServiceManager
{
    public const string ServiceName = "Bakko";
    public const string DisplayName = "Bakko - Backup PostgreSQL";

    public static string? ServiceExePath
    {
        get
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Bakko.Service.exe");
            return File.Exists(path) ? path : null;
        }
    }

    /// <summary>null quando o serviço não está instalado.</summary>
    public static ServiceControllerStatus? GetStatus()
    {
        try
        {
            using var sc = new ServiceController(ServiceName);
            return sc.Status;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    public static string Describe(ServiceControllerStatus? status) => status switch
    {
        null => "Não instalado",
        ServiceControllerStatus.Running => "Em execução",
        ServiceControllerStatus.Stopped => "Parado",
        ServiceControllerStatus.StartPending => "Iniciando...",
        ServiceControllerStatus.StopPending => "Parando...",
        ServiceControllerStatus.Paused => "Pausado",
        _ => status.ToString()!,
    };

    public static Task<bool> InstallAsync()
    {
        var exe = ServiceExePath ?? throw new FileNotFoundException("Bakko.Service.exe não encontrado junto do aplicativo.");
        var binPath = Quote($"\"{exe}\"");
        return RunElevatedAsync($"""
            New-Service -Name '{ServiceName}' -BinaryPathName {binPath} -DisplayName '{DisplayName}' -StartupType Automatic -Description 'Executa os backups agendados de PostgreSQL configurados no Bakko.'
            sc.exe failure {ServiceName} reset= 86400 actions= restart/60000/restart/60000/restart/60000 | Out-Null
            Start-Service -Name '{ServiceName}'
            """);
    }

    public static Task<bool> UninstallAsync() => RunElevatedAsync($"""
        Stop-Service -Name '{ServiceName}' -Force -ErrorAction SilentlyContinue
        sc.exe delete {ServiceName} | Out-Null
        """);

    public static Task<bool> StartAsync() => RunElevatedAsync($"Start-Service -Name '{ServiceName}'");

    public static Task<bool> StopAsync() => RunElevatedAsync($"Stop-Service -Name '{ServiceName}' -Force");

    private static string Quote(string value) => $"'{value.Replace("'", "''")}'";

    private static async Task<bool> RunElevatedAsync(string script)
    {
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes("$ErrorActionPreference = 'Stop'\n" + script));
        var psi = new ProcessStartInfo("powershell.exe",
            $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand {encoded}")
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };

        try
        {
            using var process = Process.Start(psi);
            if (process is null) return false;
            await process.WaitForExitAsync();
            return process.ExitCode == 0;
        }
        catch (Win32Exception)
        {
            // Usuário cancelou o UAC.
            return false;
        }
    }
}
