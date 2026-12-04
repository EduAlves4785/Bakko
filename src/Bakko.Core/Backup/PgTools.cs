using System.Diagnostics;
using Microsoft.Win32;

namespace Bakko.Core.Backup;

/// <summary>Localiza os binários do PostgreSQL (pg_dump / pg_restore) na máquina.</summary>
public static class PgTools
{
    public const string DumpExe = "pg_dump.exe";

    /// <summary>
    /// Ordem de busca: pasta configurada → pasta "pgsql\bin" junto do Bakko → instalações registradas
    /// pelo instalador oficial → pastas comuns (C:\PostgreSQL, Program Files) → PATH.
    /// Entre várias instalações, escolhe a versão mais nova (o pg_dump novo faz dump de servidores antigos).
    /// </summary>
    public static string? FindBinDirectory(string? configured = null)
    {
        if (!string.IsNullOrWhiteSpace(configured))
            return HasDump(configured) ? configured : null;

        var bundled = Path.Combine(AppContext.BaseDirectory, "pgsql", "bin");
        if (HasDump(bundled))
            return bundled;

        var best = FindInstallations()
            .Where(i => HasDump(i.BinDirectory))
            .OrderByDescending(i => i.Version)
            .FirstOrDefault();
        if (best is not null)
            return best.BinDirectory;

        return (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault(HasDump);
    }

    public sealed record PgInstallation(Version Version, string BinDirectory);

    public static IEnumerable<PgInstallation> FindInstallations()
    {
        var found = new Dictionary<string, PgInstallation>(StringComparer.OrdinalIgnoreCase);

        void Add(string baseDir, string? versionText)
        {
            var bin = Path.Combine(baseDir, "bin");
            if (!HasDump(bin) || found.ContainsKey(bin)) return;
            found[bin] = new PgInstallation(ParseVersion(versionText ?? Path.GetFileName(baseDir.TrimEnd('\\'))), bin);
        }

        // Instalador oficial (EDB) registra cada versão aqui.
        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\PostgreSQL\Installations");
            if (root is not null)
            {
                foreach (var name in root.GetSubKeyNames())
                {
                    using var key = root.OpenSubKey(name);
                    if (key?.GetValue("Base Directory") is string baseDir)
                        Add(baseDir, key.GetValue("Version") as string);
                }
            }
        }
        catch (Exception ex)
        {
            BakkoLog.Error("Falha ao ler instalações do PostgreSQL no registro", ex);
        }

        var roots = new[]
        {
            Path.Combine(Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\", "PostgreSQL"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PostgreSQL"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "PostgreSQL"),
        };

        foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists))
            foreach (var dir in Directory.GetDirectories(root))
                Add(dir, null);

        return found.Values;
    }

    public static string? GetDumpVersion(string binDirectory)
    {
        try
        {
            var psi = new ProcessStartInfo(Path.Combine(binDirectory, DumpExe), "--version")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var p = Process.Start(psi);
            if (p is null) return null;
            var output = p.StandardOutput.ReadToEnd().Trim();
            p.WaitForExit(5000);
            return string.IsNullOrEmpty(output) ? null : output;
        }
        catch
        {
            return null;
        }
    }

    private static bool HasDump(string? dir) =>
        !string.IsNullOrWhiteSpace(dir) && File.Exists(Path.Combine(dir, DumpExe));

    private static Version ParseVersion(string text)
    {
        var digits = new string(text.TakeWhile(c => char.IsDigit(c) || c == '.').ToArray());
        if (!digits.Contains('.')) digits += ".0";
        return Version.TryParse(digits, out var v) ? v : new Version(0, 0);
    }
}
