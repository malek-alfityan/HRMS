using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Employees;
using HRMS.Infrastructure.Identity;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Database;

/// <summary>
/// Who may see whose record. The people: a manager, two employees who report to the manager,
/// and an outsider in the same department with no manager.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class EmployeeAccessTests(TestDatabase database)
{
    [DatabaseTheory]
    [InlineData(Roles.HRManager)]
    [InlineData(Roles.HROfficer)]
    [InlineData(Roles.Auditor)]
    public async Task HrAndAuditor_SeeEveryone(string role)
    {
        await using var db = database.CreateContext();
        var people = await AddPeopleAsync(db);

        Assert.Equal(people.All, await VisibleAsync(db, people, new TestUser("not-an-employee", role)));
    }

    [DatabaseFact]
    public async Task Manager_SeesSelfAndDirectReportsOnly()
    {
        await using var db = database.CreateContext();
        var people = await AddPeopleAsync(db);

        var visible = await VisibleAsync(db, people, new TestUser(people.Manager.IdentityUserId, Roles.DepartmentManager));

        Assert.Equal([people.Manager.Id, people.Report.Id, people.Colleague.Id], visible);
    }

    [DatabaseFact]
    public async Task Employee_SeesOnlySelf_EvenWithAnotherIdInTheAddress()
    {
        await using var db = database.CreateContext();
        var people = await AddPeopleAsync(db);
        var access = new EmployeeAccess(db, new TestUser(people.Report.IdentityUserId, Roles.Employee));

        Assert.True(await access.CanViewAsync(people.Report.Id));
        Assert.False(await access.CanViewAsync(people.Colleague.Id));
        Assert.False(await access.CanViewAsync(people.Manager.Id));
        Assert.False(await access.CanViewAsync(int.MaxValue)); // Does not exist: the same answer.
    }

    [DatabaseTheory]
    [InlineData(Roles.SystemAdministrator)]
    [InlineData(Roles.DepartmentManager)] // No employee record: must not match people without a manager.
    [InlineData(Roles.Employee)]
    [InlineData(null)]
    public async Task AccountWithoutEmployeeRecord_SeesNobody(string? role)
    {
        await using var db = database.CreateContext();
        var people = await AddPeopleAsync(db);

        Assert.Empty(await VisibleAsync(db, people, new TestUser("not-an-employee", role)));
    }

    [DatabaseFact]
    public async Task DeletedEmployee_IsHiddenFromEveryone()
    {
        await using var db = database.CreateContext();
        var people = await AddPeopleAsync(db);
        db.Employees.Remove(people.Outsider);
        await db.SaveChangesAsync();

        var access = new EmployeeAccess(db, new TestUser("not-an-employee", Roles.HRManager));

        Assert.False(await access.CanViewAsync(people.Outsider.Id));
    }

    private static async Task<int[]> VisibleAsync(HrmsDbContext db, People people, ICurrentUser user)
    {
        // Other tests add employees to the same database, so look only at this test's people.
        var visible = await new EmployeeAccess(db, user).VisibleEmployeesAsync();
        return await visible.Where(e => people.All.Contains(e.Id)).OrderBy(e => e.Id).Select(e => e.Id).ToArrayAsync();
    }

    private static async Task<People> AddPeopleAsync(HrmsDbContext db)
    {
        var department = Department.Create(UniqueCode("D"), "Test department");
        var position = Position.Create(UniqueCode("P"), "Test position");
        db.AddRange(department, position);
        await db.SaveChangesAsync();

        var manager = await AddEmployeeAsync(managerId: null);
        var report = await AddEmployeeAsync(manager.Id);
        var colleague = await AddEmployeeAsync(manager.Id);
        var outsider = await AddEmployeeAsync(managerId: null);
        return new People(manager, report, colleague, outsider);

        async Task<Employee> AddEmployeeAsync(int? managerId)
        {
            var number = UniqueCode("E");
            var user = new ApplicationUser { UserName = number, Email = $"{number}@test.local" };
            db.Users.Add(user);

            var employee = Employee.Create(number, "Test", "User", user.Email, new DateOnly(2025, 1, 1),
                EmploymentStatus.Active, EmploymentType.FullTime, department.Id, position.Id, managerId);
            employee.LinkUserAccount(user.Id);
            db.Employees.Add(employee);
            await db.SaveChangesAsync();
            return employee;
        }
    }

    private static string UniqueCode(string prefix) => $"{prefix}{Guid.NewGuid():N}"[..12];

    private sealed record People(Employee Manager, Employee Report, Employee Colleague, Employee Outsider)
    {
        public int[] All => [Manager.Id, Report.Id, Colleague.Id, Outsider.Id];
    }

    private sealed class TestUser(string? userId, string? role) : ICurrentUser
    {
        public string? UserId => userId;

        public bool HasPermission(string permission) => role is not null && Permissions.RolesWith(permission).Contains(role);
    }
}
