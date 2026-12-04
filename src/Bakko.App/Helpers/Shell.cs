using System.Diagnostics;
using System.IO;

namespace Bakko.App.Helpers;

public static class Shell
{
    public static void OpenFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
    }

    public static void RevealFile(string file)
    {
        if (File.Exists(file))
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true });
        else if (Path.GetDirectoryName(file) is { } dir && Directory.Exists(dir))
            OpenFolder(dir);
    }
}
