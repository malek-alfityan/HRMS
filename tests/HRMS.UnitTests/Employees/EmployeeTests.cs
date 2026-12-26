using HRMS.Domain.Common;
using HRMS.Domain.Employees;

namespace HRMS.UnitTests.Employees;

public class EmployeeTests
{
    private static readonly DateOnly HireDate = new(2026, 1, 1);
    private static readonly DateOnly Today = new(2026, 9, 1);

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
    [InlineData(EmploymentStatus.Terminated)]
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

    [Theory]
    [InlineData(EmploymentChangeReason.Transfer, 1, 4)] // Same department.
    [InlineData(EmploymentChangeReason.Promotion, 3, 2)] // Same position.
    [InlineData(EmploymentChangeReason.ManagerChange, 3, 2)]
    [InlineData(EmploymentChangeReason.ManagerChange, 1, 4)]
    public void ChangeAssignment_RejectsAReasonThatDoesNotDescribeTheChange(
        EmploymentChangeReason reason, int departmentId, int positionId)
    {
        var employee = NewEmployee();

        Assert.Throws<DomainException>(() =>
            employee.ChangeAssignment(departmentId, positionId, null, new DateOnly(2026, 6, 1), reason));
        Assert.Single(employee.History);
    }

    [Fact]
    public void ChangeAssignment_RejectsHireAsReason()
    {
        var employee = NewEmployee();

        Assert.Throws<DomainException>(() =>
            employee.ChangeAssignment(3, 4, null, new DateOnly(2026, 6, 1), EmploymentChangeReason.Hire));
    }

    [Fact]
    public void Terminate_SetsStatusReasonAndEndDateAndClosesHistory()
    {
        var employee = NewEmployee();
        var lastDay = new DateOnly(2026, 9, 30);

        employee.Terminate(lastDay, TerminationReason.Resignation, " Moved abroad ");

        Assert.Equal(EmploymentStatus.Terminated, employee.EmploymentStatus);
        Assert.Equal(TerminationReason.Resignation, employee.TerminationReason);
        Assert.Equal("Moved abroad", employee.TerminationNote);
        Assert.Equal(lastDay, employee.EndDate);
        Assert.Equal(lastDay, Assert.Single(employee.History).EndDate);
        Assert.False(employee.IsDeleted);
    }

    [Fact]
    public void Terminate_RejectsLastDayBeforeHireDate()
    {
        var employee = NewEmployee();

        Assert.Throws<DomainException>(() => employee.Terminate(HireDate.AddDays(-1), TerminationReason.Dismissal, "Misconduct"));
    }

    [Theory]
    [InlineData(TerminationReason.Resignation)]
    [InlineData(TerminationReason.Dismissal)]
    [InlineData(TerminationReason.ContractEnded)]
    [InlineData(TerminationReason.Other)]
    public void Terminate_RequiresNote(TerminationReason reason)
    {
        var employee = NewEmployee();

        Assert.Throws<DomainException>(() => employee.Terminate(new DateOnly(2026, 9, 30), reason, "  "));
    }

    [Fact]
    public void Terminate_AllowsRetirementWithoutNote()
    {
        var employee = NewEmployee();

        employee.Terminate(new DateOnly(2026, 9, 30), TerminationReason.Retirement);

        Assert.Equal(EmploymentStatus.Terminated, employee.EmploymentStatus);
        Assert.Null(employee.TerminationNote);
    }

    [Fact]
    public void TerminatedEmployee_CannotBeChanged()
    {
        var employee = NewEmployee();
        employee.Terminate(new DateOnly(2026, 9, 30), TerminationReason.ContractEnded, "Contract not renewed");

        Assert.Throws<DomainException>(() => employee.Activate(Today));
        Assert.Throws<DomainException>(() => employee.Suspend("Investigation", Today));
        Assert.Throws<DomainException>(() =>
            employee.ChangeAssignment(3, 4, null, new DateOnly(2026, 10, 1), EmploymentChangeReason.Transfer));
    }

    [Fact]
    public void Suspend_RequiresReason()
    {
        var employee = NewEmployee();

        Assert.Throws<DomainException>(() => employee.Suspend("  ", Today));
    }

    [Fact]
    public void SuspendThenActivate_ClearsSuspensionReason()
    {
        var employee = NewEmployee();

        employee.Suspend("Administrative investigation", Today);
        Assert.Equal(EmploymentStatus.Suspended, employee.EmploymentStatus);
        Assert.Equal("Administrative investigation", employee.SuspensionReason);

        employee.Activate(Today);
        Assert.Equal(EmploymentStatus.Active, employee.EmploymentStatus);
        Assert.Null(employee.SuspensionReason);
    }

    [Fact]
    public void Suspension_IsKept_WithItsDates()
    {
        var employee = NewEmployee();

        employee.Suspend("Investigation", Today, Today.AddDays(9));
        employee.Activate(Today.AddDays(3)); // HR ends it earlier.

        var suspension = Assert.Single(employee.Suspensions);
        Assert.Equal(
            (Today, Today.AddDays(9), Today.AddDays(3)),
            (suspension.StartDate, suspension.PlannedLastDay, suspension.EndedOn));
    }

    [Theory]
    [InlineData(EmploymentStatus.Active)]
    [InlineData(EmploymentStatus.Probation)]
    public void ReturnFromSuspension_GoesOnAsBefore_FromTheDayAfterThePlannedLastDay(EmploymentStatus before)
    {
        var employee = NewEmployee(before);
        employee.Suspend("Investigation", Today, Today.AddDays(9));

        employee.ReturnFromSuspension();

        Assert.Equal((before, (string?)null), (employee.EmploymentStatus, employee.SuspensionReason));
        Assert.Equal(Today.AddDays(10), Assert.Single(employee.Suspensions).EndedOn);
    }

    [Fact]
    public void ReturnFromSuspension_NeedsAPlannedLastDay()
    {
        var employee = NewEmployee();
        Assert.Throws<DomainException>(employee.ReturnFromSuspension);

        employee.Suspend("Investigation", Today);

        Assert.Throws<DomainException>(employee.ReturnFromSuspension);
        Assert.Equal(EmploymentStatus.Suspended, employee.EmploymentStatus);
    }

    [Fact]
    public void Suspend_RejectsALastDayBeforeToday()
    {
        var employee = NewEmployee();

        Assert.Throws<DomainException>(() => employee.Suspend("Investigation", Today, Today.AddDays(-1)));
        Assert.Empty(employee.Suspensions);

        employee.Suspend("Investigation", Today, Today);
        Assert.Equal(EmploymentStatus.Suspended, employee.EmploymentStatus);
    }

    [Fact]
    public void Terminate_EndsTheSuspension()
    {
        var employee = NewEmployee();
        employee.Suspend("Investigation", Today);

        employee.Terminate(Today.AddDays(-5), TerminationReason.Dismissal, "Misconduct"); // Before the suspension started.

        Assert.Equal(Today, Assert.Single(employee.Suspensions).EndedOn);
        Assert.Null(employee.SuspensionReason);
    }

    [Fact]
    public void SuspendOrActivate_Twice_IsRefused()
    {
        var employee = NewEmployee(EmploymentStatus.Active);
        Assert.Throws<DomainException>(() => employee.Activate(Today));

        employee.Suspend("First reason", Today);

        Assert.Throws<DomainException>(() => employee.Suspend("Second reason", Today));
        Assert.Equal("First reason", employee.SuspensionReason);
    }

    [Fact]
    public void Terminate_RejectsLastDayBeforeTheCurrentAssignment()
    {
        var employee = NewEmployee();
        employee.ChangeAssignment(
            employee.DepartmentId, employee.PositionId + 1, null, HireDate.AddDays(30), EmploymentChangeReason.Promotion);

        var error = Assert.Throws<DomainException>(
            () => employee.Terminate(HireDate.AddDays(29), TerminationReason.Retirement));

        Assert.Equal("lastWorkingDay", error.Field);
        Assert.NotEqual(EmploymentStatus.Terminated, employee.EmploymentStatus);
        employee.Terminate(HireDate.AddDays(30), TerminationReason.Retirement);
    }

    [Fact]
    public void Restore_RejectsARecordThatIsNotDeleted() =>
        Assert.Throws<DomainException>(NewEmployee().Restore);

    [Fact]
    public void Activate_EndsProbation()
    {
        var employee = NewEmployee(EmploymentStatus.Probation);

        employee.Activate(Today);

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

    [Fact]
    public void Create_RejectsContractEndNotAfterHireDate()
    {
        Assert.Throws<DomainException>(() => Employee.Create("E1", "A", "B", "a@hrms.test", HireDate,
            EmploymentStatus.Active, EmploymentType.Contract, 1, 2, contractEndDate: HireDate));
    }

    [Fact]
    public void RenewContract_MovesEndDateAndKeepsHireDate()
    {
        var employee = Employee.Create("E1", "A", "B", "a@hrms.test", HireDate,
            EmploymentStatus.Active, EmploymentType.Contract, 1, 2, contractEndDate: new DateOnly(2026, 12, 31));

        employee.RenewContract(new DateOnly(2027, 12, 31));

        Assert.Equal(new DateOnly(2027, 12, 31), employee.ContractEndDate);
        Assert.Equal(HireDate, employee.HireDate);
    }

    [Fact]
    public void RenewContract_RejectsDateNotAfterCurrentEnd()
    {
        var employee = Employee.Create("E1", "A", "B", "a@hrms.test", HireDate,
            EmploymentStatus.Active, EmploymentType.Contract, 1, 2, contractEndDate: new DateOnly(2026, 12, 31));

        Assert.Throws<DomainException>(() => employee.RenewContract(new DateOnly(2026, 12, 31)));
    }

    [Fact]
    public void RenewContract_RejectsEmployeeWithoutContractEnd()
    {
        var employee = NewEmployee();

        Assert.Throws<DomainException>(() => employee.RenewContract(new DateOnly(2027, 12, 31)));
    }
}
