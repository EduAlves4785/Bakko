namespace Bakko.App.Helpers;

public static class Formatting
{
    public static string Bytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var i = 0;
        while (value >= 1024 && i < units.Length - 1)
        {
            value /= 1024;
            i++;
        }
        return i == 0 ? $"{bytes} B" : $"{value:0.#} {units[i]}";
    }

    public static string Duration(TimeSpan t) =>
        t.TotalSeconds < 60 ? $"{t.TotalSeconds:0.#}s"
        : t.TotalHours < 1 ? $"{(int)t.TotalMinutes}m {t.Seconds}s"
        : $"{(int)t.TotalHours}h {t.Minutes}m";

    public static string LocalDateTime(DateTime? utc) =>
        utc is null ? "—" : utc.Value.ToLocalTime().ToString("dd/MM/yyyy HH:mm");

    /// <summary>"Hoje às 23:00", "Amanhã às 02:00", "seg, 07/12 às 23:00".</summary>
    public static string Friendly(DateTime utc)
    {
        var local = utc.ToLocalTime();
        var today = DateTime.Today;
        if (local.Date == today) return $"Hoje às {local:HH:mm}";
        if (local.Date == today.AddDays(1)) return $"Amanhã às {local:HH:mm}";
        if (local.Date == today.AddDays(-1)) return $"Ontem às {local:HH:mm}";
        return $"{local:ddd, dd/MM} às {local:HH:mm}";
    }
}
