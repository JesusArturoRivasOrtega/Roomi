namespace Roomi.Core.Helpers;

public static class DateHelper
{
    public static string ToRelativeTime(DateTime date)
    {
        var diff = DateTime.UtcNow - date;

        if (diff.TotalSeconds < 60) return "Hace un momento";
        if (diff.TotalMinutes < 60) return $"Hace {(int)diff.TotalMinutes} min";
        if (diff.TotalHours < 24) return $"Hace {(int)diff.TotalHours} h";
        if (diff.TotalDays < 7) return $"Hace {(int)diff.TotalDays} días";
        if (diff.TotalDays < 30) return $"Hace {(int)(diff.TotalDays / 7)} semanas";
        if (diff.TotalDays < 365) return $"Hace {(int)(diff.TotalDays / 30)} meses";
        return $"Hace {(int)(diff.TotalDays / 365)} años";
    }

    public static string FormatDate(DateTime date) =>
        date.ToString("dd/MM/yyyy HH:mm");

    public static string FormatShortDate(DateTime date) =>
        date.ToString("dd MMM yyyy");

    public static string FormatDuration(int seconds)
    {
        var ts = TimeSpan.FromSeconds(seconds);
        if (ts.TotalHours >= 1)
            return $"{(int)ts.TotalHours}h {ts.Minutes}m {ts.Seconds}s";
        if (ts.TotalMinutes >= 1)
            return $"{ts.Minutes}m {ts.Seconds}s";
        return $"{seconds}s";
    }

    public static bool IsThisWeek(DateTime date)
    {
        var now = DateTime.UtcNow;
        var startOfWeek = now.AddDays(-(int)now.DayOfWeek);
        return date >= startOfWeek;
    }

    public static long ToUnixTimestamp(DateTime date) =>
        new DateTimeOffset(date).ToUnixTimeSeconds();

    public static DateTime FromUnixTimestamp(long timestamp) =>
        DateTimeOffset.FromUnixTimeSeconds(timestamp).UtcDateTime;
}
