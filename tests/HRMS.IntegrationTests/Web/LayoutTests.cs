using System.Net;
using System.Text.RegularExpressions;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Identity;
using HRMS.IntegrationTests.Database;
using HRMS.Web.Navigation;

namespace HRMS.IntegrationTests.Web;

/// <summary>What each user sees around the pages: the menu, their name and role, and the home page.</summary>
[Collection(DatabaseCollection.Name)]
public partial class LayoutTests(TestDatabase database) : WebTest
{
    [Theory]
    [InlineData(Roles.SystemAdministrator, "Audit log", "User accounts", "Work settings")]
    [InlineData(Roles.HRManager, "Dashboard", "Reports", "Audit log", "Employees", "Departments", "Positions", "Attendance", "Leave approvals", "Leave balances", "Leave types", "Public holidays")]
    [InlineData(Roles.HROfficer, "Dashboard", "Reports", "Employees", "Attendance", "Leave approvals")]
    [InlineData(Roles.DepartmentManager, "Dashboard", "Reports", "Employees", "Attendance", "Leave approvals")]
    [InlineData(Roles.Auditor, "Dashboard", "Reports", "Audit log", "Employees", "Attendance")]
    [InlineData(Roles.Employee, "Attendance")]
    public void Menu_ShowsOnlyTheSectionsOfTheRole(string role, params string[] expected)
    {
        Assert.Equal(expected, SiteMenu.ItemsFor(new UserWithRole(role)).Select(item => item.Title));
    }

    [DatabaseFact]
    public async Task Employee_SeesNameRoleAndAttendance_WithoutRepeatingTheProfile()
    {
        var user = await AddUserAsync(Roles.HRManager);
        await AddEmployeeAsync(user);

        var html = await HomePageAsync(user);

        Assert.Contains("Welcome, Huda", html);
        Assert.Contains("<strong>Huda Mansour</strong>", html);
        Assert.Contains("<span>HR Manager</span>", html);
        Assert.Contains("<h2>Attendance</h2>", html);
        Assert.DoesNotContain("Layout department", html); // It is on My profile.
        Assert.DoesNotContain("<h2>User accounts</h2>", html);
    }

    [DatabaseFact]
    public async Task ChangePasswordLink_IsOnlyOnMyProfile()
    {
        const string link = "href=\"/Account/ChangePassword\"";
        var user = await AddUserAsync(Roles.Employee);
        await AddEmployeeAsync(user);
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);

        Assert.DoesNotContain(link, await HtmlAsync(await client.GetAsync("/")));
        Assert.Contains(link, await HtmlAsync(await client.GetAsync("/MyProfile")));

        // An account without an employee record has no profile, so its menu keeps the link.
        Assert.Contains(link, await HomePageAsync(await AddUserAsync(Roles.SystemAdministrator)));
    }

    [DatabaseFact]
    public async Task AccountWithoutEmployeeRecord_SeesEmailAndNoProfile()
    {
        var user = await AddUserAsync(Roles.SystemAdministrator);

        var html = await HomePageAsync(user);

        Assert.Contains($"<strong>{user.Email}</strong>", html);
        Assert.Contains("<span>System Administrator</span>", html);
        Assert.DoesNotContain("My profile", html);
        Assert.DoesNotContain("<h2>Attendance</h2>", html);
        Assert.Matches(@"<strong>\d+</strong> Active", html);
    }

    [DatabaseTheory]
    [InlineData(Roles.SystemAdministrator)]
    [InlineData(Roles.HRManager)]
    [InlineData(Roles.HROfficer)]
    [InlineData(Roles.DepartmentManager)]
    [InlineData(Roles.Employee)]
    [InlineData(Roles.Auditor)]
    public async Task EveryMenuLink_OpensForTheRole(string role)
    {
        var user = await AddUserAsync(role);
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);
        var home = await HtmlAsync(await client.GetAsync("/"));

        var addresses = MenuLinkPattern().Matches(home).Select(match => match.Groups[1].Value).ToList();

        Assert.Contains("/", addresses);
        foreach (var address in addresses)
        {
            Assert.Equal((address, HttpStatusCode.OK), (address, (await client.GetAsync(address)).StatusCode));
        }
    }

    [DatabaseFact]
    public async Task NotFoundPage_KeepsTheMenuForASignedInUser()
    {
        var user = await AddUserAsync(Roles.Employee);
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);

        var html = await HtmlAsync(await client.GetAsync("/no-such-page"));

        Assert.Contains(UserMessages.NotFound, html);
        Assert.Contains("id=\"sidebar\"", html);
    }

    [DatabaseTheory]
    [InlineData(false, "Cancel", "Sign out")]
    [InlineData(true, "Sign out", "Cancel")]
    public async Task ChangePassword_HasNoMenuButAWayOut(bool isForced, string expected, string unexpected)
    {
        var user = await AddUserAsync(mustChangePassword: isForced);
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);

        var html = await HtmlAsync(await client.GetAsync("/Account/ChangePassword"));

        Assert.DoesNotContain("id=\"sidebar\"", html);
        Assert.Contains($">{expected}</", html);
        Assert.DoesNotContain($">{unexpected}</", html);
    }

    private async Task<string> HomePageAsync(ApplicationUser user)
    {
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);
        return await HtmlAsync(await client.GetAsync("/"));
    }

    private async Task AddEmployeeAsync(ApplicationUser user)
    {
        await using var db = database.CreateContext();
        var department = Department.Create(UniqueCode(), "Layout department");
        var position = Position.Create(UniqueCode(), "Layout position");
        db.AddRange(department, position);
        await db.SaveChangesAsync();

        var manager = NewEmployee("Maha", "Odeh", $"{UniqueCode()}@test.local", managerId: null);
        db.Employees.Add(manager);
        await db.SaveChangesAsync();

        var employee = NewEmployee("Huda", "Mansour", user.Email!, manager.Id);
        employee.LinkUserAccount(user.Id);
        db.Employees.Add(employee);
        await db.SaveChangesAsync();

        Employee NewEmployee(string firstName, string lastName, string email, int? managerId) =>
            Employee.Create(UniqueCode(), firstName, lastName, email, new DateOnly(2024, 9, 2),
                EmploymentStatus.Active, EmploymentType.FullTime, department.Id, position.Id, managerId);
    }

    [GeneratedRegex("class=\"sidebar-link\"[^>]*? href=\"([^\"]+)\"")]
    private static partial Regex MenuLinkPattern();

    private static string UniqueCode() => $"L{Guid.NewGuid():N}"[..12];

    private sealed class UserWithRole(string role) : ICurrentUser
    {
        public string? UserId => "test";

        public bool HasPermission(string permission) => Permissions.RolesWith(permission).Contains(role);
    }
}
