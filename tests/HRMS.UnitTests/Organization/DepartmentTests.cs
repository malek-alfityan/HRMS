using HRMS.Domain.Common;
using HRMS.Domain.Organization;

namespace HRMS.UnitTests.Organization;

public class DepartmentTests
{
    [Fact]
    public void Create_TrimsValuesAndUppercasesCode()
    {
        var department = Department.Create("  fin ", "  Finance ", " المالية ", "   ");

        Assert.Equal("FIN", department.Code);
        Assert.Equal("Finance", department.NameEn);
        Assert.Equal("المالية", department.NameAr);
        Assert.Null(department.Description);
    }

    [Fact]
    public void Create_StartsActiveWithDefaultLeavePercentAndNoManager()
    {
        var department = Department.Create("HR", "Human Resources");

        Assert.True(department.IsActive);
        Assert.Equal(Department.DefaultMaxLeavePercent, department.MaxLeavePercent);
        Assert.Null(department.ManagerEmployeeId);
        Assert.False(department.IsDeleted);
    }

    [Theory]
    [InlineData("", "Finance")]
    [InlineData("   ", "Finance")]
    [InlineData("FIN", "")]
    public void Create_RejectsMissingRequiredValues(string code, string nameEn)
    {
        Assert.Throws<DomainException>(() => Department.Create(code, nameEn));
    }

    [Fact]
    public void Create_RejectsCodeLongerThanMaximum()
    {
        var code = new string('A', Department.CodeMaxLength + 1);

        Assert.Throws<DomainException>(() => Department.Create(code, "Finance"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void Create_RejectsLeavePercentOutsideOneToHundred(int percent)
    {
        Assert.Throws<DomainException>(() => Department.Create("FIN", "Finance", maxLeavePercent: percent));
    }

    [Fact]
    public void AssignManager_RejectsInvalidEmployeeId()
    {
        var department = Department.Create("FIN", "Finance");

        Assert.Throws<DomainException>(() => department.AssignManager(0));
    }

    [Fact]
    public void AssignManagerThenRemoveManager_ClearsManager()
    {
        var department = Department.Create("FIN", "Finance");

        department.AssignManager(7);
        Assert.Equal(7, department.ManagerEmployeeId);

        department.RemoveManager();
        Assert.Null(department.ManagerEmployeeId);
    }

    [Fact]
    public void DeactivateThenActivate_TogglesIsActive()
    {
        var department = Department.Create("FIN", "Finance");

        department.Deactivate();
        Assert.False(department.IsActive);

        department.Activate();
        Assert.True(department.IsActive);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(5, 1)]
    [InlineData(6, 2)]
    [InlineData(10, 2)]
    public void MaxPeopleOnLeave_IsRoundedUp_AndNeverZero(int employees, int expected)
    {
        Assert.Equal(expected, Department.Create("IT", "IT").MaxPeopleOnLeave(employees));
    }
}
