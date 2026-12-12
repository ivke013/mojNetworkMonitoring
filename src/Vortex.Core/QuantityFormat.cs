namespace Vortex.Core;

public static class QuantityFormat
{
    public static string Bytes(long? value, DataOrigin origin)
    {
        if (value is null || origin == DataOrigin.Unavailable)
            return "—";

        var text = Bytes(value.Value);
        return origin == DataOrigin.Approximate ? "~" + text : text;
    }

    public static string Bytes(long value)
    {
        var absolute = Math.Abs((double)value);
        if (absolute >= 1_000_000_000d)
            return $"{value / 1_000_000_000d:0.0} GB";
        if (absolute >= 1_000_000d)
            return $"{value / 1_000_000d:0.0} MB";
        if (absolute >= 1_000d)
            return $"{value / 1_000d:0.0} KB";
        return $"{value} B";
    }

    public static string Rate(double? bytesPerSecond)
    {
        if (bytesPerSecond is null)
            return "—";

        var value = bytesPerSecond.Value;
        var absolute = Math.Abs(value);
        if (absolute >= 1_000_000_000d)
            return $"{value / 1_000_000_000d:0.0} GB/s";
        if (absolute >= 1_000_000d)
            return $"{value / 1_000_000d:0.0} MB/s";
        if (absolute >= 1_000d)
            return $"{value / 1_000d:0.0} KB/s";
        return $"{value:0} B/s";
    }

    public static string Time(DateTime? utc, DataOrigin origin)
    {
        if (utc is null || origin == DataOrigin.Unavailable)
            return "—";

        var local = utc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
        return origin == DataOrigin.FirstSeen ? local + " (prvi put viđeno)" : local;
    }

    public static string Duration(DateTime? startUtc, DateTime? endUtc, DateTime nowUtc)
    {
        if (startUtc is null)
            return "—";

        var end = endUtc ?? nowUtc;
        if (end < startUtc)
            return "—";

        var span = end - startUtc.Value;
        if (span.TotalHours >= 1)
            return $"{(int)span.TotalHours}:{span.Minutes:00}:{span.Seconds:00}";
        return $"{span.Minutes:00}:{span.Seconds:00}";
    }
}
