using System.Globalization;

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

        var error = Assert.Throws<DomainException>(() => type.Update("Unpaid", null, false, usesBalance: true, 0, true, 0, null, false, false));
        Assert.Equal(nameof(LeaveType.DefaultDaysPerYear), error.Field);
    }

    [Theory]
    [InlineData("2024-03-10", false, 14)]
    [InlineData("2026-01-31", false, 14)]
    [InlineData("2026-07-01", false, 7)]
    [InlineData("2026-02-15", false, 13)] // 12.83
    [InlineData("2026-12-20", false, 1)] // 1.17
    [InlineData("2026-07-01", true, 3.5)]
    [InlineData("2025-12-01", true, 3.5)]
    [InlineData("2026-12-20", true, 1)]
    [InlineData("2021-12-31", false, 21)] // Completes five years in 2026.
    [InlineData("2022-01-01", false, 14)]
    [InlineData("2027-01-01", false, 0)]
    public void EntitledDays_FollowServiceMonthsAndProbation(string hireDate, bool isOnProbation, decimal expected)
    {
        var annual = LeaveType.Create("Annual", null, true, true, 14, true, daysAfterLongService: 21, isProrated: true, carriesOver: true);

        Assert.Equal(expected, annual.EntitledDays(2026, DateOnly.Parse(hireDate, CultureInfo.InvariantCulture), isOnProbation));
    }

    [Fact]
    public void EntitledDays_OfATypeThatIsNotProrated_AreAlwaysWhole()
    {
        var sick = LeaveType.Create("Sick", null, true, true, 14, false);

        Assert.Equal(14, sick.EntitledDays(2026, new DateOnly(2026, 12, 1), isOnProbation: true));
    }

    [Fact]
    public void DaysAfterLongService_CannotBeFewerThanTheDaysPerYear()
    {
        var error = Assert.Throws<DomainException>(() => LeaveType.Create("Annual", null, true, true, 14, true, daysAfterLongService: 13));

        Assert.Equal(nameof(LeaveType.DaysAfterLongService), error.Field);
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
