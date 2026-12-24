namespace HRMS.Application.Common;

/// <summary>
/// The date at the company, wherever the server is. Times are stored in UTC; near midnight
/// the UTC date and the date in Amman are different days.
/// </summary>
public sealed class CompanyClock(TimeProvider timeProvider, TimeZoneInfo timeZone)
{
    public DateOnly Today =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), timeZone).DateTime);
}
