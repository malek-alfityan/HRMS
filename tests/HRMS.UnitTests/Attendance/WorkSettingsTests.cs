using HRMS.Domain.Attendance;
using HRMS.Domain.Common;

namespace HRMS.UnitTests.Attendance;

public class WorkSettingsTests
{
    private static readonly DateOnly Monday = new(2026, 12, 21);
    private static readonly DateOnly Friday = new(2026, 12, 25);

    [Fact]
    public void CreateDefault_UsesAgreedValues()
    {
        var settings = WorkSettings.CreateDefault();

        Assert.Equal(new TimeOnly(8, 0), settings.WorkStart);
        Assert.Equal(new TimeOnly(17, 0), settings.WorkEnd);
        Assert.Equal(10, settings.LateGraceMinutes);
        Assert.Equal(15, settings.EarlyArrivalMinutes);
        Assert.Equal(WeekDays.Friday | WeekDays.Saturday, settings.WeekendDays);
    }

    [Fact]
    public void IsWeekend_FridayYesMondayNo()
    {
        var settings = WorkSettings.CreateDefault();

        Assert.True(settings.IsWeekend(Friday));
        Assert.False(settings.IsWeekend(Monday));
    }

    [Theory]
    [InlineData(8, 10, false)]
    [InlineData(8, 11, true)]
    public void IsLate_UsesGraceMinutes(int hour, int minute, bool expected)
    {
        var settings = WorkSettings.CreateDefault();

        Assert.Equal(expected, settings.IsLate(new TimeOnly(hour, minute)));
    }

    [Theory]
    [InlineData(7, 45, false)]
    [InlineData(7, 44, true)]
    public void IsOutsideWorkHours_WhenTooEarly(int hour, int minute, bool expected)
    {
        var settings = WorkSettings.CreateDefault();

        Assert.Equal(expected, settings.IsOutsideWorkHours(Monday, new TimeOnly(hour, minute), isPublicHoliday: false));
    }

    [Fact]
    public void IsOutsideWorkHours_OnWeekendOrHoliday()
    {
        var settings = WorkSettings.CreateDefault();
        var nine = new TimeOnly(9, 0);

        Assert.True(settings.IsOutsideWorkHours(Friday, nine, isPublicHoliday: false));
        Assert.True(settings.IsOutsideWorkHours(Monday, nine, isPublicHoliday: true));
    }

    [Fact]
    public void Update_RejectsEndNotAfterStart()
    {
        var settings = WorkSettings.CreateDefault();

        Assert.Throws<DomainException>(() =>
            settings.Update(new TimeOnly(17, 0), new TimeOnly(8, 0), 10, 15, WeekDays.Friday));
    }

    [Fact]
    public void Update_RejectsWholeWeekAsWeekend()
    {
        var settings = WorkSettings.CreateDefault();

        Assert.Throws<DomainException>(() =>
            settings.Update(new TimeOnly(8, 0), new TimeOnly(17, 0), 10, 15, WeekDays.All));
    }

    [Fact]
    public void Update_ChangesWeekend()
    {
        var settings = WorkSettings.CreateDefault();

        settings.Update(new TimeOnly(9, 0), new TimeOnly(18, 0), 5, 30, WeekDays.Saturday | WeekDays.Sunday);

        Assert.False(settings.IsWeekend(Friday));
        Assert.Equal(new TimeOnly(9, 0), settings.WorkStart);
    }
}
