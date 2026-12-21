using HRMS.Domain.Attendance;
using HRMS.Domain.Common;

namespace HRMS.UnitTests.Attendance;

public class PublicHolidayTests
{
    [Fact]
    public void Create_DefaultsToManualSource()
    {
        var holiday = PublicHoliday.Create(new DateOnly(2026, 5, 25), " Independence Day ", "عيد الاستقلال");

        Assert.Equal("Independence Day", holiday.NameEn);
        Assert.Equal(HolidaySource.Manual, holiday.Source);
    }

    [Fact]
    public void Create_RejectsMissingEnglishName()
    {
        Assert.Throws<DomainException>(() => PublicHoliday.Create(new DateOnly(2026, 5, 25), ""));
    }
}
