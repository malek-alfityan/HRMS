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

    /// <summary>A date and time that someone typed, as UTC for storing.</summary>
    public DateTime ToUtc(DateOnly date, TimeOnly time) =>
        TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(time, DateTimeKind.Unspecified), timeZone);
}
