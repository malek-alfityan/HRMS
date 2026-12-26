namespace HRMS.Application.Common;

/// <summary>
/// The date at the company, wherever the server is. Times are stored in UTC; near midnight
/// the UTC date and the date in Amman are different days.
/// </summary>
public sealed class CompanyClock(TimeProvider timeProvider, TimeZoneInfo timeZone)
{
    public DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

    public DateOnly Today => DateOnly.FromDateTime(ToCompanyTime(UtcNow));

    /// <summary>A stored UTC time as the clock at the company showed it.</summary>
    public DateTime ToCompanyTime(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), timeZone);

    /// <summary>
    /// The first moment of a company day, as UTC. When the clock changes at midnight, 00:00 can be missing or come twice;
    /// then this is the moment the new day begins.
    /// </summary>
    public DateTime StartOfDay(DateOnly date)
    {
        var midnight = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        var offset = timeZone.IsAmbiguousTime(midnight)
            ? timeZone.GetAmbiguousTimeOffsets(midnight).Max()
            : timeZone.GetUtcOffset(midnight);
        var start = new DateTime(Math.Max(0, midnight.Ticks - offset.Ticks), DateTimeKind.Utc);

        // A missing 00:00 can come out as an hour of the day before.
        var shown = ToCompanyTime(start);
        return shown < midnight ? start + (midnight - shown) : start;
    }

    /// <summary>A date and time that someone typed, as UTC for storing.</summary>
    public DateTime ToUtc(DateOnly date, TimeOnly time) =>
        TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(time, DateTimeKind.Unspecified), timeZone);
}
