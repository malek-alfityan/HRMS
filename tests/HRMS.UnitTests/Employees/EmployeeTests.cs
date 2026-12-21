using HRMS.Domain.Common;
using HRMS.Domain.Employees;

namespace HRMS.UnitTests.Employees;

public class EmployeeTests
{
    private static readonly DateOnly HireDate = new(2026, 1, 1);

    private static Employee NewEmployee(
        EmploymentStatus status = EmploymentStatus.Probation,
        string email = "sami.haddad@hrms.test") =>
        Employee.Create(" e100 ", "Sami", "Haddad", email, HireDate, status, EmploymentType.FullTime,
            departmentId: 1, positionId: 2, managerEmployeeId: 5);

    [Fact]
    public void Create_NormalizesNumberAndEmailAndAddsHireRow()
    {
        var employee = NewEmployee(email: " Sami.Haddad@HRMS.test ");

        Assert.Equal("E100", employee.EmployeeNumber);
        Assert.Equal("sami.haddad@hrms.test", employee.WorkEmail);

        var row = Assert.Single(employee.History);
        Assert.Equal(EmploymentChangeReason.Hire, row.ChangeReason);
        Assert.Equal(HireDate, row.StartDate);
        Assert.Equal(1, row.DepartmentId);
        Assert.Equal(5, row.ManagerEmployeeId);
        Assert.True(row.IsCurrent);
    }

    [Theory]
    [InlineData(EmploymentStatus.Suspended)]
    [InlineData(EmploymentStatus.Resigned)]
    public void Create_RejectsStartingStatusOtherThanActiveOrProbation(EmploymentStatus status)
    {
        Assert.Throws<DomainException>(() => NewEmployee(status));
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("sami@")]
    [InlineData("")]
    public void Create_RejectsInvalidEmail(string email)
    {
        Assert.Throws<DomainException>(() => NewEmployee(email: email));
    }

    [Fact]
    public void Create_RejectsInvalidDepartmentId()
    {
        Assert.Throws<DomainException>(() => Employee.Create("E1", "A", "B", "a@hrms.test", HireDate,
            EmploymentStatus.Active, EmploymentType.FullTime, departmentId: 0, positionId: 2));
    }

    [Fact]
    public void ChangeAssignment_ClosesCurrentRowAndOpensNewOne()
    {
        var employee = NewEmployee();
        var effective = new DateOnly(2026, 6, 1);

        employee.ChangeAssignment(departmentId: 3, positionId: 4, managerEmployeeId: 9, effective,
            EmploymentChangeReason.Transfer);

        Assert.Equal(3, employee.DepartmentId);
        Assert.Equal(4, employee.PositionId);
        Assert.Equal(9, employee.ManagerEmployeeId);
        Assert.Equal(2, employee.History.Count);

        var old = employee.History.Single(h => !h.IsCurrent);
        Assert.Equal(new DateOnly(2026, 5, 31), old.EndDate);

        var current = employee.History.Single(h => h.IsCurrent);
        Assert.Equal(effective, current.StartDate);
        Assert.Equal(EmploymentChangeReason.Transfer, current.ChangeReason);
    }

    [Fact]
    public void ChangeAssignment_RejectsDateNotAfterCurrentStart()
    {
        var employee = NewEmployee();

        Assert.Throws<DomainException>(() =>
            employee.ChangeAssignment(3, 4, null, HireDate, EmploymentChangeReason.Transfer));
    }

    [Fact]
    public void ChangeAssignment_RejectsSameAssignment()
    {
        var employee = NewEmployee();

        Assert.Throws<DomainException>(() =>
            employee.ChangeAssignment(1, 2, 5, new DateOnly(2026, 6, 1), EmploymentChangeReason.Promotion));
    }

    [Fact]
    public void ChangeAssignment_RejectsHireAsReason()
    {
        var employee = NewEmployee();

        Assert.Throws<DomainException>(() =>
            employee.ChangeAssignment(3, 4, null, new DateOnly(2026, 6, 1), EmploymentChangeReason.Hire));
    }

    [Fact]
    public void Resign_SetsStatusAndEndDateAndClosesHistory()
    {
        var employee = NewEmployee();
        var lastDay = new DateOnly(2026, 9, 30);

        employee.Resign(lastDay);

        Assert.Equal(EmploymentStatus.Resigned, employee.EmploymentStatus);
        Assert.Equal(lastDay, employee.EndDate);
        Assert.Equal(lastDay, Assert.Single(employee.History).EndDate);
        Assert.False(employee.IsDeleted);
    }

    [Fact]
    public void Resign_RejectsLastDayBeforeHireDate()
    {
        var employee = NewEmployee();

        Assert.Throws<DomainException>(() => employee.Resign(HireDate.AddDays(-1)));
    }

    [Fact]
    public void ResignedEmployee_CannotBeChanged()
    {
        var employee = NewEmployee();
        employee.Resign(new DateOnly(2026, 9, 30));

        Assert.Throws<DomainException>(employee.Activate);
        Assert.Throws<DomainException>(employee.Suspend);
        Assert.Throws<DomainException>(() =>
            employee.ChangeAssignment(3, 4, null, new DateOnly(2026, 10, 1), EmploymentChangeReason.Transfer));
    }

    [Fact]
    public void Activate_EndsProbation()
    {
        var employee = NewEmployee(EmploymentStatus.Probation);

        employee.Activate();

        Assert.Equal(EmploymentStatus.Active, employee.EmploymentStatus);
    }

    [Fact]
    public void LinkUserAccount_RejectsSecondAccount()
    {
        var employee = NewEmployee();
        employee.LinkUserAccount("user-1");

        Assert.Equal("user-1", employee.IdentityUserId);
        Assert.Throws<DomainException>(() => employee.LinkUserAccount("user-2"));
    }

    [Fact]
    public void UpdateDetails_KeepsArabicNamesOptional()
    {
        var employee = NewEmployee();

        employee.UpdateDetails("Sami", "Haddad", " سامي ", "  ", "sami@hrms.test", null, EmploymentType.Contract, null);

        Assert.Equal("سامي", employee.FirstNameAr);
        Assert.Null(employee.LastNameAr);
        Assert.Equal(EmploymentType.Contract, employee.EmploymentType);
    }
}
