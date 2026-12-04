using System.Security.AccessControl;
using System.Security.Principal;

namespace Bakko.Core;

/// <summary>
/// Locais compartilhados entre o aplicativo e o serviço do Windows.
/// Tudo fica em C:\ProgramData\Bakko para que o serviço (LocalSystem) e o usuário enxerguem os mesmos dados.
/// </summary>
public static class BakkoPaths
{
    /// <summary>
    /// Pode ser trocada pela variável de ambiente BAKKO_DATA_DIR (útil para testes e para uma instalação portátil).
    /// </summary>
    public static string DataDirectory { get; } =
        Environment.GetEnvironmentVariable("BAKKO_DATA_DIR") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Bakko");

    public static string DatabasePath => Path.Combine(DataDirectory, "bakko.db");
    public static string LogsDirectory => Path.Combine(DataDirectory, "logs");
    public static string DefaultBackupDirectory => Path.Combine(DataDirectory, "backups");

    public static void EnsureCreated()
    {
        var created = !Directory.Exists(DataDirectory);
        var dir = Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(LogsDirectory);

        if (created)
            GrantUsersModify(dir);
    }

    /// <summary>
    /// Garante que tanto o usuário quanto o serviço consigam gravar na pasta,
    /// não importa qual dos dois a criou primeiro.
    /// </summary>
    private static void GrantUsersModify(DirectoryInfo dir)
    {
        try
        {
            var security = dir.GetAccessControl();
            var users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
            security.AddAccessRule(new FileSystemAccessRule(
                users,
                FileSystemRights.Modify,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));
            dir.SetAccessControl(security);
        }
        catch (Exception ex)
        {
            BakkoLog.Error("Não foi possível ajustar as permissões da pasta de dados", ex);
        }
    }
}
