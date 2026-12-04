namespace Bakko.Core;

/// <summary>Log simples em arquivo texto, um arquivo por dia e por processo (app / service).</summary>
public static class BakkoLog
{
    private static readonly object Gate = new();

    public static string Source { get; set; } = "app";

    public static void Info(string message) => Write("INFO", message);

    public static void Error(string message, Exception? ex = null) =>
        Write("ERRO", ex is null ? message : $"{message}: {ex}");

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(BakkoPaths.LogsDirectory);
                var file = Path.Combine(BakkoPaths.LogsDirectory, $"{Source}-{DateTime.Now:yyyyMMdd}.log");
                File.AppendAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // Log nunca deve derrubar o backup.
        }
    }
}
