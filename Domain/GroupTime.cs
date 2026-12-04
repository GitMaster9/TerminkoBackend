namespace TerminkoBackend.Domain;

/// <summary>Converts a group's local date and time to UTC.</summary>
public static class GroupTime
{
    /// <summary>
    /// E.g. Tue 8 Dec 2026, 20:00 in Europe/Zagreb -> 19:00 UTC, and 20:00 stays 20:00
    /// across summer/winter time. A local time that doesn't exist (the night clocks jump
    /// forward, e.g. 02:30) moves one hour later.
    /// </summary>
    public static DateTime ToUtc(DateOnly localDate, TimeOnly localTime, TimeZoneInfo timeZone)
    {
        DateTime local = localDate.ToDateTime(localTime, DateTimeKind.Unspecified);

        if (timeZone.IsInvalidTime(local))
        {
            local = local.AddHours(1);
        }

        return TimeZoneInfo.ConvertTimeToUtc(local, timeZone);
    }
}
