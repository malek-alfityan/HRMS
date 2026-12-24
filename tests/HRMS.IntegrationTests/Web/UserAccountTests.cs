using System.Net;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Audit;
using HRMS.Domain.Employees;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Identity;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Web;

/// <summary>What the Admin does with login accounts, and what it means for the owner of the account.</summary>
[Collection(DatabaseCollection.Name)]
public class UserAccountTests(TestDatabase database) : WebTest(checkSessionsOnEveryRequest: true)
{
    private const string Temporary = "Temporary_Pass2!";

    [DatabaseFact]
    public async Task NewAccount_MustChangeItsPassword_ThenWorks()
    {
        await AddRoleAsync(Roles.Employee);
        var employee = await AddEmployeeAsync();
        var (admin, _) = await SignedInAsync(Roles.SystemAdministrator);
        var email = $"{Guid.NewGuid():N}@test.local";
        Assert.Contains($"value=\"{employee}\"", await admin.GetStringAsync("/Users/Create"));

        var response = await CreateAsync(admin, employee, Roles.Employee, email);

        var id = response.Headers.Location!.OriginalString.Split('/')[^1];
        Assert.Equal($"/Users/Manage/{id}", response.Headers.Location.OriginalString);
        Assert.DoesNotContain($"value=\"{employee}\"", await admin.GetStringAsync("/Users/Create")); // Has an account now.
        var owner = NewClient();
        await SignInAsync(owner, email, Temporary);
        Assert.Equal("/Account/ChangePassword", (await owner.GetAsync("/")).Headers.Location?.OriginalString);
        await PostFormAsync(owner, "/Account/ChangePassword", "/Account/ChangePassword", new()
        {
            ["CurrentPassword"] = Temporary, ["NewPassword"] = Password, ["ConfirmPassword"] = Password,
        });
        Assert.Contains("Welcome, Sami", await owner.GetStringAsync("/"));

        // The list shows the sign-in, and the audit log has the details but not the password.
        var row = (await admin.GetStringAsync($"/Users?search={email}")).Split("<tbody>")[1];
        Assert.Contains("Sami User", row);
        Assert.DoesNotContain("Never", row);
        var log = Assert.Single(await LogsOfAsync(id), l => l.Action == "User.Created");
        Assert.Contains(email, log.ChangesJson);
        Assert.DoesNotContain(Temporary, log.ChangesJson);
    }

    [DatabaseFact]
    public async Task Create_ExplainsWhatIsWrong()
    {
        await AddRoleAsync(Roles.Employee);
        var employee = await AddEmployeeAsync();
        var (admin, adminUser) = await SignedInAsync(Roles.SystemAdministrator);
        var email = $"{Guid.NewGuid():N}@test.local";

        Assert.Contains(UserMessages.AccountNeedsEmployee, await HtmlAsync(await CreateAsync(admin, null, Roles.HRManager, email)));
        Assert.Contains(
            UserMessages.AccountEmailInUse, await HtmlAsync(await CreateAsync(admin, employee, Roles.Employee, adminUser.Email!)));
        Assert.Contains(UserMessages.AccountRoleNotAvailable, await HtmlAsync(await CreateAsync(admin, employee, "Owner", email)));
        Assert.Contains(
            "at least one uppercase", await HtmlAsync(await CreateAsync(admin, employee, Roles.Employee, email, "alllowercase")));

        await AddRoleAsync(Roles.Auditor);
        // Nothing was left behind by the failed attempts, and an Auditor needs no employee.
        Assert.Equal(HttpStatusCode.Redirect, (await CreateAsync(admin, null, Roles.Auditor, email)).StatusCode);
        Assert.Contains(
            UserMessages.AccountEmployeeNotAvailable,
            await HtmlAsync(await CreateAsync(admin, int.MaxValue, Roles.Employee, $"x{email}")));
    }

    [DatabaseFact]
    public async Task ChangeRole_EndsTheSession_AndGivesTheNewPermissions()
    {
        var (owner, user) = await SignedInAsync(Roles.Employee);
        await AddEmployeeAsync(user.Id);
        await AddRoleAsync(Roles.HROfficer);
        var (admin, adminUser) = await SignedInAsync(Roles.SystemAdministrator);

        await SaveAsync(admin, user, "ChangeRole", new() { ["Role"] = Roles.HROfficer }, UserMessages.AccountRoleChanged);

        AssertSentToLogin(await owner.GetAsync("/"));
        var again = NewClient();
        await SignInAsync(again, user.Email!, Password);
        Assert.Equal(HttpStatusCode.OK, (await again.GetAsync("/Employees/Create")).StatusCode);
        var log = Assert.Single(await LogsOfAsync(user.Id), l => l.Action == "User.RoleChanged");
        Assert.Equal((adminUser.Id, """{"Role":{"old":"Employee","new":"HROfficer"}}"""), (log.ActorUserId, log.ChangesJson));
    }

    [DatabaseFact]
    public async Task AccountWithoutEmployee_CannotGetAnEmployeeRole()
    {
        var auditor = await AddUserAsync(Roles.Auditor);
        var (admin, _) = await SignedInAsync(Roles.SystemAdministrator);

        var html = await RefusedAsync(admin, auditor, "ChangeRole", new() { ["Role"] = Roles.HRManager });

        Assert.Contains(UserMessages.AccountRoleNeedsEmployee, html);
    }

    [DatabaseFact]
    public async Task ResetPassword_EndsTheSessionAndTheLock()
    {
        var (owner, user) = await SignedInAsync(Roles.Auditor);
        var (admin, _) = await SignedInAsync(Roles.SystemAdministrator);
        for (var i = 0; i < 5; i++)
        {
            await SignInAsync(NewClient(), user.Email!, "Wrong_Pass1!");
        }

        Assert.Contains(
            "at least one uppercase",
            await RefusedAsync(admin, user, "ResetPassword", new() { ["TemporaryPassword"] = "alllowercase" }));
        await SaveAsync(admin, user, "ResetPassword", new() { ["TemporaryPassword"] = Temporary }, UserMessages.AccountPasswordReset);

        AssertSentToLogin(await owner.GetAsync("/"));
        await AssertCannotSignInAsync(user, Password);
        var again = NewClient();
        await SignInAsync(again, user.Email!, Temporary);
        Assert.Equal("/Account/ChangePassword", (await again.GetAsync("/")).Headers.Location?.OriginalString);
    }

    [DatabaseFact]
    public async Task DisabledAccount_IsClosedUntilItIsEnabled()
    {
        var (owner, user) = await SignedInAsync(Roles.Auditor);
        var (admin, _) = await SignedInAsync(Roles.SystemAdministrator);

        await SaveAsync(admin, user, "Disable", [], UserMessages.AccountDisabled);

        AssertSentToLogin(await owner.GetAsync("/"));
        await AssertCannotSignInAsync(user, Password);
        Assert.Contains(user.Email!, await admin.GetStringAsync($"/Users?search={user.Email}&status=Disabled"));
        Assert.Contains("No accounts match", await admin.GetStringAsync($"/Users?search={user.Email}&status=Active"));

        // A new password does not open it again; only the Admin's Enable does.
        await SaveAsync(admin, user, "ResetPassword", new() { ["TemporaryPassword"] = Temporary }, UserMessages.AccountPasswordReset);
        await AssertCannotSignInAsync(user, Temporary);
        await SaveAsync(admin, user, "Enable", [], UserMessages.AccountEnabled);
        Assert.Equal(HttpStatusCode.Redirect, (await SignInAsync(NewClient(), user.Email!, Temporary)).StatusCode);
    }

    [DatabaseFact]
    public async Task ReturningEmployee_KeepsTheAccount()
    {
        var user = await AddUserAsync(Roles.Employee);
        var old = await AddEmployeeAsync(user.Id);
        var returned = await AddEmployeeAsync();
        var (admin, _) = await SignedInAsync(Roles.SystemAdministrator);
        var fields = new Dictionary<string, string> { ["EmployeeId"] = $"{returned}", ["LinkPassword"] = Temporary };

        // Not while the first service continues.
        Assert.DoesNotContain("Link account", await admin.GetStringAsync($"/Users/Manage/{user.Id}"));
        Assert.Contains(UserMessages.AccountLinkNotAllowed, await RefusedAsync(admin, user, "Link", fields));

        await using (var db = database.CreateContext())
        {
            (await db.Employees.Include(e => e.History).SingleAsync(e => e.Id == old))
                .Terminate(new DateOnly(2025, 6, 30), TerminationReason.Retirement);
            await db.SaveChangesAsync();
        }

        await AssertCannotSignInAsync(user, Password);
        await SaveAsync(admin, user, "Link", fields, UserMessages.AccountLinked);

        Assert.Equal(HttpStatusCode.Redirect, (await SignInAsync(NewClient(), user.Email!, Temporary)).StatusCode);
        await using var after = database.CreateContext();
        Assert.Null((await after.Employees.SingleAsync(e => e.Id == old)).IdentityUserId);
        Assert.Equal(user.Id, (await after.Employees.SingleAsync(e => e.Id == returned)).IdentityUserId);
    }

    [DatabaseFact]
    public async Task Admin_CannotManageTheirOwnAccount()
    {
        var (admin, user) = await SignedInAsync(Roles.SystemAdministrator);

        Assert.DoesNotContain("Disable account", await admin.GetStringAsync($"/Users/Manage/{user.Id}"));
        foreach (var (action, fields) in new (string, Dictionary<string, string>)[]
        {
            ("Disable", []), ("ChangeRole", new() { ["Role"] = Roles.Auditor }),
            ("ResetPassword", new() { ["TemporaryPassword"] = Temporary }),
        })
        {
            Assert.Contains(UserMessages.OwnAccountChange, await RefusedAsync(admin, user, action, fields));
        }

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/Users")).StatusCode);
    }

    [DatabaseFact]
    public async Task LastActiveAdmin_CannotBeDisabledOrMoved()
    {
        var (admin, _) = await SignedInAsync(Roles.SystemAdministrator);
        var last = await AddUserAsync(Roles.SystemAdministrator);
        await using (var db = database.CreateContext())
        {
            // Everyone else was disabled a moment ago, but the first Admin still has an open session.
            await db.Users.Where(u => u.Id != last.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.LockoutEnd, ApplicationUser.DisabledUntil));
        }

        Assert.Contains(UserMessages.LastAdministrator, await RefusedAsync(admin, last, "Disable", []));
        Assert.Contains(
            UserMessages.LastAdministrator, await RefusedAsync(admin, last, "ChangeRole", new() { ["Role"] = Roles.Auditor }));
    }

    [DatabaseTheory]
    [InlineData(Roles.HRManager)]
    [InlineData(Roles.Auditor)]
    public async Task OtherRoles_CannotOpenOrChangeAccounts(string role)
    {
        var target = await AddUserAsync(Roles.Auditor);
        var (client, _) = await SignedInAsync(role);

        foreach (var url in new[] { "/Users", "/Users/Create", $"/Users/Manage/{target.Id}" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(url)).StatusCode);
        }

        foreach (var action in new[] { "Create", "ChangeRole", "ResetPassword", "Disable", "Enable", "Link" })
        {
            Assert.Equal(
                HttpStatusCode.Forbidden,
                (await PostFormAsync(client, "/Account/ChangePassword", $"/Users/{action}/{target.Id}", [])).StatusCode);
        }
    }

    private static Task<HttpResponseMessage> CreateAsync(
        HttpClient admin, int? employeeId, string role, string email, string password = Temporary) =>
        PostFormAsync(admin, "/Users/Create", "/Users/Create", new()
        {
            ["EmployeeId"] = $"{employeeId}", ["Role"] = role, ["Email"] = email, ["TemporaryPassword"] = password,
        });

    private static async Task SaveAsync(
        HttpClient admin, ApplicationUser user, string action, Dictionary<string, string> fields, string successMessage)
    {
        var page = $"/Users/Manage/{user.Id}";
        var response = await PostFormAsync(admin, page, $"/Users/{action}/{user.Id}", fields);
        Assert.Equal(page, response.Headers.Location?.OriginalString);
        Assert.Contains(successMessage, await HtmlAsync(await admin.GetAsync(page)));
    }

    private static async Task<string> RefusedAsync(
        HttpClient admin, ApplicationUser user, string action, Dictionary<string, string> fields)
    {
        // The token comes from another page, because the account page may have no form.
        var response = await PostFormAsync(admin, "/Users/Create", $"/Users/{action}/{user.Id}", fields);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await HtmlAsync(response);
    }

    private async Task AssertCannotSignInAsync(ApplicationUser user, string password) =>
        Assert.Contains(UserMessages.SignInFailed, await HtmlAsync(await SignInAsync(NewClient(), user.Email!, password)));

    private static void AssertSentToLogin(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Account/Login", response.Headers.Location!.PathAndQuery);
    }

    private async Task<(HttpClient Client, ApplicationUser User)> SignedInAsync(string role)
    {
        var user = await AddUserAsync(role);
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);
        return (client, user);
    }

    /// <summary>The test database starts without roles; each one is created with its first user.</summary>
    private Task AddRoleAsync(string role) => AddUserAsync(role);

    private async Task<List<AuditLog>> LogsOfAsync(string userId)
    {
        await using var db = database.CreateContext();
        return await db.AuditLogs.Where(l => l.EntityName == "User" && l.EntityId == userId).ToListAsync();
    }

    private async Task<int> AddEmployeeAsync(string? userId = null)
    {
        await using var db = database.CreateContext();
        var department = Department.Create(UniqueCode(), "Account department");
        db.Departments.Add(department);
        await db.SaveChangesAsync();
        var position = Position.Create(UniqueCode(), "Account position", departmentId: department.Id);
        db.Positions.Add(position);
        await db.SaveChangesAsync();
        var number = UniqueCode();
        var employee = Employee.Create(number, "Sami", "User", $"{number}@test.local", new DateOnly(2025, 1, 1),
            EmploymentStatus.Active, EmploymentType.FullTime, department.Id, position.Id);
        if (userId is not null)
        {
            employee.LinkUserAccount(userId);
        }

        db.Employees.Add(employee);
        await db.SaveChangesAsync();
        return employee.Id;
    }

    private static string UniqueCode() => $"U{Guid.NewGuid():N}"[..12].ToUpperInvariant();
}
