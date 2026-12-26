using HRMS.Application.Common;

namespace HRMS.UnitTests;

public class CompanyClockTests
{
    [Theory]
    [InlineData("2026-12-24T20:59:00Z", "2026-12-24")]
    [InlineData("2026-12-24T21:00:00Z", "2026-12-25")] // Midnight in Amman (UTC+3), still the 24th in UTC.
    public void Today_IsTheDateAtTheCompany(string utcNow, string expected)
    {
        var clock = new CompanyClock(new FixedTime(DateTimeOffset.Parse(utcNow)), TimeZoneInfo.FindSystemTimeZoneById("Asia/Amman"));

        Assert.Equal(DateOnly.Parse(expected), clock.Today);
        Assert.Equal(clock.Today, DateOnly.FromDateTime(clock.ToCompanyTime(DateTimeOffset.Parse(utcNow).UtcDateTime)));
    }

    [Fact]
    public void ToUtc_IsTheOppositeOfToCompanyTime()
    {
        var clock = new CompanyClock(TimeProvider.System, TimeZoneInfo.FindSystemTimeZoneById("Asia/Amman"));

        var utc = clock.ToUtc(new DateOnly(2026, 12, 24), new TimeOnly(1, 30));

        Assert.Equal(new DateTime(2026, 12, 23, 22, 30, 0), utc);
        Assert.Equal(DateTimeKind.Utc, utc.Kind);
        Assert.Equal(new DateTime(2026, 12, 24, 1, 30, 0), clock.ToCompanyTime(utc));
    }

    [Theory]
    [InlineData("2026-12-24", "2026-12-23T21:00:00Z")]
    [InlineData("2021-03-26", "2021-03-25T22:00:00Z")] // Summer time began: 00:00 did not exist, the day began at 01:00.
    [InlineData("2021-10-29", "2021-10-28T21:00:00Z")] // Summer time ended: 00:00 came twice, the day began with the first.
    [InlineData("0001-01-01", "0001-01-01T00:00:00Z")]
    public void StartOfDay_IsTheFirstMomentOfTheDay(string date, string expected)
    {
        var clock = new CompanyClock(TimeProvider.System, TimeZoneInfo.FindSystemTimeZoneById("Asia/Amman"));

        Assert.Equal(DateTimeOffset.Parse(expected).UtcDateTime, clock.StartOfDay(DateOnly.Parse(date)));
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
