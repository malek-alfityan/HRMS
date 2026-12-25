using HRMS.Domain.Common;
using HRMS.Domain.LeaveManagement;

namespace HRMS.UnitTests.LeaveManagement;

public class LeaveTypeTests
{
    [Fact]
    public void Create_StartsActive()
    {
        var annual = LeaveType.Create("Annual", "سنوية", isPaid: true, usesBalance: true, 14, countsTowardDepartmentLimit: true);

        Assert.True(annual.IsActive);
        Assert.Equal(14, annual.DefaultDaysPerYear);
    }

    [Fact]
    public void Create_RejectsNegativeDays()
    {
        Assert.Throws<DomainException>(() => LeaveType.Create("Annual", null, true, true, -1, true));
    }

    [Fact]
    public void Days_BelongOnlyToATypeWithABalance()
    {
        var type = LeaveType.Create("Unpaid", null, isPaid: false, usesBalance: false, 14, countsTowardDepartmentLimit: true);
        Assert.Equal(0, type.DefaultDaysPerYear);

        var error = Assert.Throws<DomainException>(() => type.Update("Unpaid", null, false, usesBalance: true, 0, true, 0));
        Assert.Equal(nameof(LeaveType.DefaultDaysPerYear), error.Field);
    }

    [Theory]
    [InlineData(0, 2026, 12, 20, false)]
    [InlineData(0, 2026, 12, 21, true)]
    [InlineData(7, 2026, 12, 14, true)]
    [InlineData(7, 2026, 12, 13, false)]
    public void AllowsStartDate_UsesMaxPastDays(int maxPastDays, int year, int month, int day, bool expected)
    {
        var type = LeaveType.Create("Sick", null, true, false, 14, false, maxPastDays);
        var today = new DateOnly(2026, 12, 21);

        Assert.Equal(expected, type.AllowsStartDate(new DateOnly(year, month, day), today));
    }
}
