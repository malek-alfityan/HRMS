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

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
