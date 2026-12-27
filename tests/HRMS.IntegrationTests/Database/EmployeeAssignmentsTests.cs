using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Database;

/// <summary>
/// Transfer, promotion and change of manager (UC-10). The people: a department with a head, two employees
/// who report to the head, and one employee who reports to the first of those two.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class EmployeeAssignmentsTests(TestDatabase database)
{
    private static readonly DateOnly HireDate = new(2025, 1, 1);
    private static readonly DateOnly ChangeDate = new(2025, 6, 1);

    private readonly CompanyClock _clock = new(TimeProvider.System, TimeZoneInfo.Utc);

    [DatabaseFact]
    public async Task Transfer_AddsHistory_AndHandsOverTheDepartment()
    {
        var team = await AddTeamAsync();
        var target = await AddTeamAsync();

        await ChangeAsync(team.Head, TransferTo(target) with { ManagerEmployeeId = target.Head, ReportsManagerEmployeeId = team.Second });

        await using var db = database.CreateContext();
        var head = await LoadAsync(db, team.Head);
        Assert.Equal(
            (target.DepartmentId, target.PositionId, target.Head),
            (head.DepartmentId, head.PositionId, head.ManagerEmployeeId));
        Assert.Equal(
            [(EmploymentChangeReason.Hire, HireDate, ChangeDate.AddDays(-1)), (EmploymentChangeReason.Transfer, ChangeDate, null)],
            head.History.OrderBy(h => h.StartDate).Select(h => (h.ChangeReason, h.StartDate, h.EndDate)));

        // The old department has no manager; the new one keeps its own.
        Assert.Null((await db.Departments.SingleAsync(d => d.Id == team.DepartmentId)).ManagerEmployeeId);
        Assert.Equal(target.Head, (await db.Departments.SingleAsync(d => d.Id == target.DepartmentId)).ManagerEmployeeId);

        // The first report follows the new manager, who has none themselves for now. Lower levels do not change.
        var first = await LoadAsync(db, team.First);
        Assert.Equal((team.DepartmentId, team.Second), (first.DepartmentId, first.ManagerEmployeeId));
        Assert.Equal(
            (EmploymentChangeReason.ManagerChange, ChangeDate, team.Second),
            first.History.Where(h => h.IsCurrent).Select(h => (h.ChangeReason, h.StartDate, h.ManagerEmployeeId)).Single());
        Assert.Null((await LoadAsync(db, team.Second)).ManagerEmployeeId);
        Assert.Equal(team.First, (await LoadAsync(db, team.Lower)).ManagerEmployeeId);
        Assert.Single((await LoadAsync(db, team.Lower)).History);
    }

    [DatabaseFact]
    public async Task Reports_NeedAChosenManager_OrNoManagerOnPurpose()
    {
        var team = await AddTeamAsync();
        var target = await AddTeamAsync();
        var outsider = target.Second;

        await AssertRefusedAsync(team.Head, TransferTo(target), UserMessages.ReportsNeedAManager, "ReportsManagerEmployeeId");
        foreach (var wrong in new[] { team.Lower, team.Head, outsider, int.MaxValue })
        {
            await AssertRefusedAsync(
                team.Head, TransferTo(target) with { ReportsManagerEmployeeId = wrong },
                UserMessages.ReportsManagerNotAvailable, "ReportsManagerEmployeeId");
        }

        await using var db = database.CreateContext();
        Assert.Equal(team.DepartmentId, (await LoadAsync(db, team.Head)).DepartmentId); // Nothing was saved.
        Assert.Equal([team.First, team.Second], (await Service(db).ListReportsManagerOptionsAsync(team.Head)).Select(o => o.EmployeeId).Order());

        await ChangeAsync(team.Head, TransferTo(target) with { ReportsManagerEmployeeId = Handover.NoManager });
        await using var after = database.CreateContext();
        Assert.Null((await LoadAsync(after, team.First)).ManagerEmployeeId);
        Assert.Null((await LoadAsync(after, team.Second)).ManagerEmployeeId);
    }

    [DatabaseFact]
    public async Task ReportWhoStartedAfterTheEffectiveDate_ChangesOnTheirSecondDay()
    {
        var team = await AddTeamAsync();
        var target = await AddTeamAsync();
        var late = await AddEmployeeAsync(team.DepartmentId, team.PositionId, team.Head, ChangeDate.AddDays(10));

        await ChangeAsync(team.Head, TransferTo(target) with { ReportsManagerEmployeeId = team.First });

        await using var db = database.CreateContext();
        Assert.Equal(ChangeDate.AddDays(11), (await LoadAsync(db, late)).History.Single(h => h.IsCurrent).StartDate);
    }

    [DatabaseFact]
    public async Task Promotion_InTheSameDepartment_KeepsTheReportsAndTheDepartment()
    {
        var team = await AddTeamAsync();
        var newPosition = await AddPositionAsync(team.DepartmentId);

        await ChangeAsync(team.Head, new(EmploymentChangeReason.Promotion, ChangeDate, team.DepartmentId, newPosition, null, null));

        await using var db = database.CreateContext();
        Assert.Equal(newPosition, (await LoadAsync(db, team.Head)).PositionId);
        Assert.Equal(team.Head, (await LoadAsync(db, team.First)).ManagerEmployeeId);
        Assert.Equal(team.Head, (await db.Departments.SingleAsync(d => d.Id == team.DepartmentId)).ManagerEmployeeId);
    }

    [DatabaseFact]
    public async Task Manager_CannotBeTheEmployeeOrSomeoneBelow()
    {
        var team = await AddTeamAsync();

        foreach (var wrong in new[] { team.First, team.Lower, team.Head })
        {
            await AssertRefusedAsync(team.Head, NewManager(wrong), UserMessages.ManagerReportsToEmployee, "ManagerEmployeeId");
        }

        await ChangeAsync(team.Lower, NewManager(team.Second));
        await using var db = database.CreateContext();
        Assert.Equal(team.Second, (await LoadAsync(db, team.Lower)).ManagerEmployeeId);

        AssignmentChange NewManager(int id) =>
            new(EmploymentChangeReason.ManagerChange, ChangeDate, team.DepartmentId, team.PositionId, id, null);
    }

    [DatabaseFact]
    public async Task NewAssignment_MustFitTogether()
    {
        var team = await AddTeamAsync();
        var target = await AddTeamAsync();
        var closed = await AddTeamAsync();
        await using (var db = database.CreateContext())
        {
            (await db.Departments.SingleAsync(d => d.Id == closed.DepartmentId)).Deactivate();
            await db.SaveChangesAsync();
        }

        var valid = TransferTo(target);
        await AssertRefusedAsync(team.Lower, TransferTo(closed), UserMessages.EmployeeDepartmentNotAvailable, "DepartmentId");
        await AssertRefusedAsync(team.Lower, valid with { PositionId = team.PositionId }, UserMessages.EmployeePositionNotAvailable, "PositionId");
        await AssertRefusedAsync(team.Lower, valid with { ManagerEmployeeId = team.Head }, UserMessages.EmployeeManagerNotAvailable, "ManagerEmployeeId");
        await AssertRefusedAsync(
            team.Lower, valid with { EffectiveDate = _clock.Today.AddDays(2) }, UserMessages.EffectiveDateInFuture, "EffectiveDate");
    }

    [DatabaseFact]
    public async Task InactivePosition_DoesNotBlockANewManager()
    {
        var team = await AddTeamAsync();
        await using (var db = database.CreateContext())
        {
            (await db.Positions.SingleAsync(p => p.Id == team.PositionId)).Deactivate();
            await db.SaveChangesAsync();
        }

        await ChangeAsync(
            team.Lower, new(EmploymentChangeReason.ManagerChange, ChangeDate, team.DepartmentId, team.PositionId, team.Second, null));
    }

    [DatabaseFact]
    public async Task Change_FailsWhenSomeoneSavedAfterTheFormWasOpened()
    {
        var team = await AddTeamAsync();
        var target = await AddTeamAsync();
        await using var db = database.CreateContext();
        var opened = (await Service(db).FindCurrentAsync(team.Lower))!;
        Assert.Equal((HireDate, 0, false), (opened.Since, opened.DirectReportCount, opened.IsDepartmentManager));

        await ChangeAsync(team.Lower, TransferTo(target));

        var late = TransferTo(await AddTeamAsync()) with { EffectiveDate = ChangeDate.AddDays(5) };
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => Service(db).ChangeAsync(team.Lower, late, opened.RowVersion));
    }

    [DatabaseFact]
    public async Task FormerEmployee_CannotBeMoved()
    {
        var team = await AddTeamAsync();
        await using var db = database.CreateContext();
        (await LoadAsync(db, team.Lower)).Terminate(new DateOnly(2025, 3, 1), TerminationReason.Retirement);
        await db.SaveChangesAsync();

        Assert.Null(await Service(db).FindCurrentAsync(team.Lower));
        Assert.False(await Service(db).ChangeAsync(int.MaxValue, TransferTo(team), []));
    }

    private EmployeeAssignments Service(HrmsDbContext db) => new(
        db, new AssignmentRules(db), new DepartmentHandover(db), new EmployeeChangeSaver(db, []), _clock, new TestDatabase.TestCurrentUser());

    private static AssignmentChange TransferTo(Team team) =>
        new(EmploymentChangeReason.Transfer, ChangeDate, team.DepartmentId, team.PositionId, null, null);

    /// <summary>Opens the record and saves the change, like one user with one form.</summary>
    private async Task ChangeAsync(int employeeId, AssignmentChange change)
    {
        await using var db = database.CreateContext();
        var opened = (await Service(db).FindCurrentAsync(employeeId))!;
        Assert.True(await Service(db).ChangeAsync(employeeId, change, opened.RowVersion));
    }

    private async Task AssertRefusedAsync(int employeeId, AssignmentChange change, string message, string field)
    {
        var error = await Assert.ThrowsAsync<DomainException>(() => ChangeAsync(employeeId, change));
        Assert.Equal((message, field), (error.Message, error.Field));
    }

    private static Task<Employee> LoadAsync(HrmsDbContext db, int id) =>
        db.Employees.Include(e => e.History).SingleAsync(e => e.Id == id);

    private async Task<Team> AddTeamAsync()
    {
        int departmentId;
        await using (var db = database.CreateContext())
        {
            var department = Department.Create(UniqueCode(), "Test department");
            db.Departments.Add(department);
            await db.SaveChangesAsync();
            departmentId = department.Id;
        }

        var positionId = await AddPositionAsync(departmentId);
        var head = await AddEmployeeAsync(departmentId, positionId, null, HireDate);
        var first = await AddEmployeeAsync(departmentId, positionId, head, HireDate);
        var second = await AddEmployeeAsync(departmentId, positionId, head, HireDate);
        var lower = await AddEmployeeAsync(departmentId, positionId, first, HireDate);

        await using (var db = database.CreateContext())
        {
            (await db.Departments.SingleAsync(d => d.Id == departmentId)).AssignManager(head);
            await db.SaveChangesAsync();
        }

        return new Team(departmentId, positionId, head, first, second, lower);
    }

    private async Task<int> AddPositionAsync(int departmentId)
    {
        await using var db = database.CreateContext();
        var position = Position.Create(UniqueCode(), "Test position", departmentId: departmentId);
        db.Positions.Add(position);
        await db.SaveChangesAsync();
        return position.Id;
    }

    private async Task<int> AddEmployeeAsync(int departmentId, int positionId, int? managerId, DateOnly hireDate)
    {
        await using var db = database.CreateContext();
        var number = UniqueCode();
        var employee = Employee.Create(number, "Test", "User", $"{number}@test.local", hireDate,
            EmploymentStatus.Active, EmploymentType.FullTime, departmentId, positionId, managerId);
        db.Employees.Add(employee);
        await db.SaveChangesAsync();
        return employee.Id;
    }

    private static string UniqueCode() => $"A{Guid.NewGuid():N}"[..12].ToUpperInvariant();

    private sealed record Team(int DepartmentId, int PositionId, int Head, int First, int Second, int Lower);
}
