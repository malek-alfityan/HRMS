using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Employees;
using HRMS.Infrastructure.Identity;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Database;

/// <summary>Searching, filtering, sorting and paging employees, and reading one record (FR-02).</summary>
[Collection(DatabaseCollection.Name)]
public sealed class EmployeeDirectoryTests : IAsyncDisposable
{
    private readonly HrmsDbContext _db;
    private readonly string _tag = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
    private int _count;

    public EmployeeDirectoryTests(TestDatabase database) => _db = database.CreateContext();

    public ValueTask DisposeAsync() => _db.DisposeAsync();

    [DatabaseFact]
    public async Task Search_FindsByNumberNameArabicNameAndEmail()
    {
        var team = await AddTeamAsync();
        var sami = await AddAsync(team, "Sami", $"Nasser{_tag}");
        sami.UpdateDetails("Sami", $"Nasser{_tag}", "سامي", $"ناصر{_tag}", sami.WorkEmail, null, sami.EmploymentType, null);
        await AddAsync(team, "Dana", $"Odeh{_tag}");
        await _db.SaveChangesAsync();

        foreach (var text in new[]
                 {
                     sami.EmployeeNumber.ToLowerInvariant(), $" Sami Nasser{_tag} ", $"سامي ناصر{_tag}", sami.WorkEmail,
                 })
        {
            Assert.Equal([sami.Id], await IdsAsync(new() { Search = text }));
        }
    }

    [DatabaseFact]
    public async Task List_ShowsCurrentEmployees_UnlessAnotherStatusIsChosen()
    {
        var team = await AddTeamAsync();
        var active = await AddAsync(team);
        var probation = await AddAsync(team, status: EmploymentStatus.Probation);
        var suspended = await AddAsync(team);
        suspended.Suspend("Under review", TestData.Today);
        var terminated = await AddAsync(team);
        terminated.Terminate(new DateOnly(2025, 6, 1), TerminationReason.Retirement);
        _db.Employees.Remove(await AddAsync(team));
        await _db.SaveChangesAsync();

        Assert.Equal([active.Id, probation.Id, suspended.Id], await WithStatusAsync(EmployeeStatusFilter.Current));
        Assert.Equal([active.Id], await WithStatusAsync(EmployeeStatusFilter.Active));
        Assert.Equal([probation.Id], await WithStatusAsync(EmployeeStatusFilter.Probation));
        Assert.Equal([suspended.Id], await WithStatusAsync(EmployeeStatusFilter.Suspended));
        Assert.Equal([terminated.Id], await WithStatusAsync(EmployeeStatusFilter.Terminated));
        Assert.Equal([active.Id, probation.Id, suspended.Id, terminated.Id], await WithStatusAsync(EmployeeStatusFilter.All));

        Task<int[]> WithStatusAsync(EmployeeStatusFilter status) =>
            IdsAsync(new() { DepartmentId = team.Department.Id, Status = status });
    }

    [DatabaseFact]
    public async Task Sort_WorksForEveryColumn_InBothDirections()
    {
        var team = await AddTeamAsync();
        var first = await AddAsync(team, "Amal", hireDate: new DateOnly(2024, 1, 1));
        var second = await AddAsync(team, "Basel", hireDate: new DateOnly(2025, 1, 1), status: EmploymentStatus.Probation);

        foreach (var sort in Enum.GetValues<EmployeeSort>())
        {
            var ascending = await IdsAsync(new() { DepartmentId = team.Department.Id, Sort = sort });
            var descending = await IdsAsync(new() { DepartmentId = team.Department.Id, Sort = sort, Descending = true });

            Assert.Equal([first.Id, second.Id], ascending);

            // Both have the same department and position, so those two columns fall back to the id.
            int[] expected = sort is EmployeeSort.Department or EmployeeSort.Position
                ? [first.Id, second.Id]
                : [second.Id, first.Id];
            Assert.Equal(expected, descending);
        }
    }

    [DatabaseFact]
    public async Task Paging_ShowsEveryoneOnce_AndStopsAtTheLastPage()
    {
        var team = await AddTeamAsync();
        for (var i = 0; i < IEmployeeDirectory.PageSize + 2; i++)
        {
            await AddAsync(team);
        }

        var first = await PageAsync(1);
        var second = await PageAsync(2);

        Assert.Equal((12, 2, 1, 10), (first.TotalCount, first.PageCount, first.FirstRow, first.LastRow));
        Assert.Equal((11, 12), (second.FirstRow, second.LastRow));
        Assert.Equal(12, first.Items.Concat(second.Items).Select(e => e.Id).Distinct().Count());
        Assert.Equal(2, (await PageAsync(99)).Page);
        Assert.Equal(1, (await PageAsync(-5)).Page);

        Task<PagedList<EmployeeListItem>> PageAsync(int page) =>
            Directory(Roles.HRManager).ListAsync(new() { DepartmentId = team.Department.Id, Page = page });
    }

    [DatabaseFact]
    public async Task Manager_FindsOnlySelfAndDirectReports()
    {
        var team = await AddTeamAsync();
        var manager = await AddAsync(team, withAccount: true);
        var report = await AddAsync(team, managerId: manager.Id);
        var outsider = await AddAsync(team);
        var directory = Directory(Roles.DepartmentManager, manager.IdentityUserId);

        var list = await directory.ListAsync(new() { DepartmentId = team.Department.Id, Status = EmployeeStatusFilter.All });

        Assert.Equal([manager.Id, report.Id], list.Items.Select(e => e.Id));
        Assert.NotNull(await directory.FindAsync(report.Id));
        Assert.Null(await directory.FindAsync(outsider.Id));
        Assert.Null(await directory.FindAsync(int.MaxValue));
    }

    [DatabaseFact]
    public async Task Profile_ShowsNamesAndTheWholeHistory()
    {
        var team = await AddTeamAsync();
        var newTeam = await AddTeamAsync();
        var manager = await AddAsync(newTeam, "Lina", "Saleh");
        var employee = await AddAsync(team, withAccount: true);
        employee.ChangeAssignment(
            newTeam.Department.Id, newTeam.Position.Id, manager.Id, new DateOnly(2025, 6, 1), EmploymentChangeReason.Transfer);
        await _db.SaveChangesAsync();

        var profile = (await Directory(Roles.HROfficer).FindAsync(employee.Id))!;

        Assert.Equal(
            (newTeam.Department.NameEn, newTeam.Position.TitleEn, "Lina Saleh"),
            (profile.Department, profile.Position, profile.Manager));
        Assert.Equal(
            [
                new(EmploymentChangeReason.Transfer, newTeam.Department.NameEn, newTeam.Position.TitleEn, "Lina Saleh", new(2025, 6, 1), null),
                new EmploymentPeriod(EmploymentChangeReason.Hire, team.Department.NameEn, team.Position.TitleEn, null, new(2025, 1, 1), new(2025, 5, 31)),
            ],
            profile.History);

        var own = await Directory(Roles.Employee, employee.IdentityUserId).FindOwnAsync();
        Assert.Equal(employee.Id, own!.Id);
        Assert.Null(await Directory(Roles.SystemAdministrator).FindOwnAsync());
    }

    [DatabaseFact]
    public async Task Reasons_AreOnlyForHrAndTheAuditor()
    {
        var team = await AddTeamAsync();
        var manager = await AddAsync(team, withAccount: true);
        var suspended = await AddAsync(team, managerId: manager.Id, withAccount: true);
        suspended.Suspend("Under review", TestData.Today);
        var former = await AddAsync(team, managerId: manager.Id);
        former.Terminate(new DateOnly(2025, 6, 1), TerminationReason.Dismissal, "Private note");
        await _db.SaveChangesAsync();

        foreach (var role in new[] { Roles.HRManager, Roles.HROfficer, Roles.Auditor })
        {
            Assert.Equal("Under review", (await Directory(role).FindAsync(suspended.Id))!.SuspensionReason);
            var left = (await Directory(role).FindAsync(former.Id))!;
            Assert.Equal((TerminationReason.Dismissal, "Private note"), (left.TerminationReason, left.TerminationNote));
        }

        var asManager = Directory(Roles.DepartmentManager, manager.IdentityUserId);
        var formerForManager = (await asManager.FindAsync(former.Id))!;
        Assert.Equal(EmploymentStatus.Terminated, formerForManager.Status);
        Assert.Null(formerForManager.TerminationReason);
        Assert.Null(formerForManager.TerminationNote);
        Assert.Null((await asManager.FindAsync(suspended.Id))!.SuspensionReason);
        Assert.Null((await Directory(Roles.Employee, suspended.IdentityUserId).FindOwnAsync())!.SuspensionReason);
    }

    private async Task<int[]> IdsAsync(EmployeeQuery query) =>
        [.. (await Directory(Roles.HRManager).ListAsync(query)).Items.Select(e => e.Id)];

    private EmployeeDirectory Directory(string role, string? userId = "not-an-employee")
    {
        var user = new TestUser(userId, role);
        return new EmployeeDirectory(_db, new EmployeeAccess(_db, user), user);
    }

    private async Task<Team> AddTeamAsync()
    {
        var code = $"{_tag}{++_count:000}";
        var team = new Team(Department.Create(code, $"Department {code}"), Position.Create(code, $"Position {code}"));
        _db.AddRange(team.Department, team.Position);
        await _db.SaveChangesAsync();
        return team;
    }

    private async Task<Employee> AddAsync(
        Team team,
        string firstName = "Test",
        string lastName = "User",
        EmploymentStatus status = EmploymentStatus.Active,
        DateOnly? hireDate = null,
        int? managerId = null,
        bool withAccount = false)
    {
        var number = $"{_tag}{++_count:000}";
        var employee = Employee.Create(number, firstName, lastName, $"{number}@test.local", hireDate ?? new DateOnly(2025, 1, 1),
            status, EmploymentType.FullTime, team.Department.Id, team.Position.Id, managerId);

        if (withAccount)
        {
            var user = new ApplicationUser { UserName = number, Email = employee.WorkEmail };
            _db.Users.Add(user);
            employee.LinkUserAccount(user.Id);
        }

        _db.Employees.Add(employee);
        await _db.SaveChangesAsync();
        return employee;
    }

    private sealed record Team(Department Department, Position Position);

    private sealed class TestUser(string? userId, string role) : ICurrentUser
    {
        public string? UserId => userId;

        public bool HasPermission(string permission) => Permissions.RolesWith(permission).Contains(role);
    }
}
