using Bakko.Core.Backup;
using Bakko.Core.Data;

namespace Bakko.App;

/// <summary>Instâncias compartilhadas pelo app (o app é pequeno o bastante para dispensar um container de DI).</summary>
public static class AppServices
{
    public static BakkoDatabase Database { get; } = new();
    public static BackupEngine Engine { get; } = new(Database);
}
