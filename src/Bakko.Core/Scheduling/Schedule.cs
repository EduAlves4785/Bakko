using System.Globalization;
using Bakko.Core.Models;
using Cronos;

namespace Bakko.Core.Scheduling;

/// <summary>Converte as opções amigáveis de agendamento em cron e calcula a próxima execução.</summary>
public static class Schedule
{
    private static readonly string[] DayNames = ["Dom", "Seg", "Ter", "Qua", "Qui", "Sex", "Sáb"];

    public static bool TryParseTime(string? value, out int hour, out int minute)
    {
        hour = minute = 0;
        if (!TimeOnly.TryParseExact(value?.Trim(), ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            return false;

        hour = time.Hour;
        minute = time.Minute;
        return true;
    }

    public static int[] ParseDays(string? value) =>
        (value ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(d => int.TryParse(d, out var day) ? day : -1)
            .Where(d => d is >= 0 and <= 6)
            .Distinct()
            .Order()
            .ToArray();

    public static string? ToCron(BackupJob job)
    {
        if (job.ScheduleType == ScheduleType.Interval)
        {
            var hours = Math.Clamp(job.IntervalHours, 1, 23);
            return hours == 1 ? "0 * * * *" : $"0 */{hours} * * *";
        }

        if (job.ScheduleType is not (ScheduleType.Daily or ScheduleType.Weekly))
            return null;

        if (!TryParseTime(job.ScheduleTime, out var h, out var m))
            return null;

        if (job.ScheduleType == ScheduleType.Daily)
            return $"{m} {h} * * *";

        var days = ParseDays(job.ScheduleDays);
        return days.Length == 0 ? null : $"{m} {h} * * {string.Join(',', days)}";
    }

    public static DateTime? NextOccurrenceUtc(BackupJob job, DateTime fromUtc)
    {
        var cron = ToCron(job);
        if (cron is null)
            return null;

        return CronExpression.Parse(cron)
            .GetNextOccurrence(DateTime.SpecifyKind(fromUtc, DateTimeKind.Utc), TimeZoneInfo.Local);
    }

    public static string Describe(BackupJob job)
    {
        var time = TryParseTime(job.ScheduleTime, out var h, out var m) ? $"{h:00}:{m:00}" : "?";

        switch (job.ScheduleType)
        {
            case ScheduleType.Daily:
                return $"Todos os dias às {time}";

            case ScheduleType.Weekly:
                var days = ParseDays(job.ScheduleDays);
                if (days.Length == 7) return $"Todos os dias às {time}";
                if (days.SequenceEqual([1, 2, 3, 4, 5])) return $"Dias úteis às {time}";
                if (days.Length == 0) return "Nenhum dia selecionado";
                return $"{string.Join(", ", days.Select(d => DayNames[d]))} às {time}";

            case ScheduleType.Interval:
                var hours = Math.Clamp(job.IntervalHours, 1, 23);
                return hours == 1 ? "A cada hora" : $"A cada {hours} horas";

            default:
                return "Somente manual";
        }
    }

    public static IReadOnlyList<string> ShortDayNames => DayNames;
}
