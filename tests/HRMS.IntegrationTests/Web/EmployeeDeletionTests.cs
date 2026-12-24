using System.Net;
using System.Text.RegularExpressions;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Identity;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Web;

/// <summary>Deleting a record added by mistake, restoring it, and who holds a work email.</summary>
[Collection(DatabaseCollection.Name)]
public partial class EmployeeDeletionTests(TestDatabase database) : WebTest
{
    private static readonly DateOnly HireDate = new(2025, 1, 1);

    [DatabaseFact]
    public async Task Record_IsDeleted_ThenRestoredAsItWas()
    {
        var home = await AddDepartmentAsync();
        var account = await AddUserAsync(Roles.Employee);
        var manager = await AddEmployeeAsync(home);
        var employee = await AddEmployeeAsync(home, manager, account.Id);
        var before = await LoadAsync(employee);
        var (client, hrManager) = await SignedInAsync(Roles.HRManager);

        Assert.Contains($"href=\"/Employees/Delete/{employee}\"", await client.GetStringAsync($"/Employees/Details/{employee}"));
        Assert.Contains("in the last 24 hours", await client.GetStringAsync($"/Employees/Delete/{employee}"));
        var deleted = await DeleteAsync(client, employee);

        Assert.Equal("/Employees", deleted.Headers.Location?.OriginalString);
        Assert.Contains(UserMessages.EmployeeDeleted, await client.GetStringAsync("/Employees"));
        Assert.Contains(
            "No employees match", await client.GetStringAsync($"/Employees?search={before.EmployeeNumber}&status=All"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/Employees/Details/{employee}")).StatusCode);
        Assert.Contains(UserMessages.SignInFailed, await HtmlAsync(await SignInAsync(NewClient(), account.Email!, Password)));
        var row = await DeletedRowAsync(client, employee);
        Assert.Contains(before.EmployeeNumber, row);
        Assert.Contains(hrManager.Email!, row); // This user has no employee record, so the email is shown.

        var restored = await RestoreAsync(client, employee);

        Assert.Equal($"/Employees/Details/{employee}", restored.Headers.Location?.OriginalString);
        Assert.Contains(UserMessages.EmployeeRestored, await client.GetStringAsync($"/Employees/Details/{employee}"));
        var after = await LoadAsync(employee);
        Assert.Equal(
            (before.EmployeeNumber, before.HireDate, (int?)manager, account.Id, (DateTime?)null, (string?)null),
            (after.EmployeeNumber, after.HireDate, after.ManagerEmployeeId, after.IdentityUserId, after.DeletedAtUtc, after.DeletedByUserId));
        Assert.Single(after.History);

        await using var db = database.CreateContext();
        var actions = await db.AuditLogs
            .Where(l => l.EntityName == nameof(Employee) && l.EntityId == $"{employee}" && l.ActorUserId == hrManager.Id)
            .OrderBy(l => l.Id)
            .Select(l => l.Action)
            .ToListAsync();
        Assert.Equal(["Employee.Deleted", "Employee.Restored"], actions);
    }

    [DatabaseFact]
    public async Task OldRecord_CannotBeDeleted()
    {
        var employee = await AddEmployeeAsync(await AddDepartmentAsync());
        var (client, _) = await SignedInAsync(Roles.HRManager);
        var version = VersionIn(await client.GetStringAsync($"/Employees/Delete/{employee}"));
        await using (var db = database.CreateContext())
        {
            await db.Employees.Where(e => e.Id == employee)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.CreatedAtUtc, DateTime.UtcNow.AddHours(-25)));
        }

        Assert.DoesNotContain("Delete record", await client.GetStringAsync($"/Employees/Details/{employee}"));
        Assert.Equal(
            $"/Employees/Details/{employee}",
            (await client.GetAsync($"/Employees/Delete/{employee}")).Headers.Location?.OriginalString);

        // The page was opened in time, but the button was pressed too late.
        var late = await PostFormAsync(
            client, "/Account/ChangePassword", $"/Employees/Delete/{employee}", new() { ["RowVersion"] = version });
        Assert.Contains(UserMessages.DeleteTimePassed, await HtmlAsync(late));
        Assert.False((await LoadAsync(employee)).IsDeleted);
    }

    [DatabaseFact]
    public async Task ManagersAndTheUserThemselves_CannotBeDeleted()
    {
        var home = await AddDepartmentAsync();
        var (client, user) = await SignedInAsync(Roles.HRManager);
        var own = await AddEmployeeAsync(home, userId: user.Id);
        var head = await AddEmployeeAsync(home);
        var lead = await AddEmployeeAsync(home);
        await AddEmployeeAsync(home, lead);
        await using (var db = database.CreateContext())
        {
            (await db.Departments.SingleAsync(d => d.Id == home.DepartmentId)).AssignManager(head);
            await db.SaveChangesAsync();
        }

        Assert.Contains(UserMessages.OwnRecordDelete, await HtmlAsync(await DeleteAsync(client, own)));
        Assert.Contains(UserMessages.DepartmentManagerDelete, await HtmlAsync(await DeleteAsync(client, head)));
        Assert.Contains(UserMessages.ManagerWithReportsDelete, await HtmlAsync(await DeleteAsync(client, lead)));
    }

    [DatabaseFact]
    public async Task Delete_IsRefused_WhenSomeoneSavedAfterThePageWasOpened()
    {
        var employee = await AddEmployeeAsync(await AddDepartmentAsync());
        var (client, _) = await SignedInAsync(Roles.HRManager);
        var opened = VersionIn(await client.GetStringAsync($"/Employees/Delete/{employee}"));
        await using (var db = database.CreateContext())
        {
            (await db.Employees.SingleAsync(e => e.Id == employee)).Suspend("Test");
            await db.SaveChangesAsync();
        }

        var url = $"/Employees/Delete/{employee}";
        var html = await HtmlAsync(await PostFormAsync(client, url, url, new() { ["RowVersion"] = opened }));

        Assert.Contains(UserMessages.RecordChangedByAnotherUser, html);
        Assert.Equal(opened, VersionIn(html)); // A second click is refused too.
        Assert.False((await LoadAsync(employee)).IsDeleted);
    }

    [DatabaseFact]
    public async Task Restore_LeavesOutAManagerWhoIsGone()
    {
        var home = await AddDepartmentAsync();
        var manager = await AddEmployeeAsync(home);
        var employee = await AddEmployeeAsync(home, manager);
        var (client, _) = await SignedInAsync(Roles.HRManager);
        await DeleteAsync(client, employee);
        await using (var db = database.CreateContext())
        {
            (await db.Employees.Include(e => e.History).SingleAsync(e => e.Id == manager))
                .Terminate(new DateOnly(2025, 6, 30), TerminationReason.Retirement);
            await db.SaveChangesAsync();
        }

        await RestoreAsync(client, employee);

        Assert.Contains(
            UserMessages.EmployeeRestoredWithoutManager, await client.GetStringAsync($"/Employees/Details/{employee}"));
        var restored = await LoadAsync(employee);
        Assert.Null(restored.ManagerEmployeeId);
        Assert.Equal(
            [(EmploymentChangeReason.Hire, (int?)manager), (EmploymentChangeReason.ManagerChange, null)],
            restored.History.OrderBy(h => h.StartDate).Select(h => (h.ChangeReason, h.ManagerEmployeeId)));
    }

    [DatabaseFact]
    public async Task Restore_IsRefused_WhenTheEmailWasTaken()
    {
        var home = await AddDepartmentAsync();
        var employee = await AddEmployeeAsync(home, email: "taken.delete@test.local");
        var (client, _) = await SignedInAsync(Roles.HRManager);
        await DeleteAsync(client, employee);
        await AddEmployeeAsync(home, email: "taken.delete@test.local");

        Assert.Contains(UserMessages.RestoreEmailInUse, await HtmlAsync(await RestoreAsync(client, employee)));
        Assert.True((await LoadAsync(employee)).IsDeleted);
    }

    [DatabaseFact]
    public async Task FormerEmployeeWhoReturns_GetsANewRecordWithTheSameEmail()
    {
        const string email = "returning@test.local";
        var home = await AddDepartmentAsync();
        var old = await AddEmployeeAsync(home, email: email);
        var (client, _) = await SignedInAsync(Roles.HRManager);
        var fields = new Dictionary<string, string>
        {
            ["FirstNameEn"] = "Sami", ["LastNameEn"] = "User", ["WorkEmail"] = email, ["EmploymentType"] = "FullTime",
            ["HireDate"] = "2025-09-01", ["Status"] = "Active",
            ["DepartmentId"] = $"{home.DepartmentId}", ["PositionId"] = $"{home.PositionId}",
        };
        Assert.Contains(
            UserMessages.WorkEmailInUse,
            await HtmlAsync(await PostFormAsync(client, "/Employees/Create", "/Employees/Create", fields)));

        await using (var db = database.CreateContext())
        {
            (await db.Employees.Include(e => e.History).SingleAsync(e => e.Id == old))
                .Terminate(new DateOnly(2025, 6, 30), TerminationReason.Retirement);
            await db.SaveChangesAsync();
        }

        var added = await PostFormAsync(client, "/Employees/Create", "/Employees/Create", fields);

        Assert.Equal(HttpStatusCode.Redirect, added.StatusCode);
        await using var after = database.CreateContext();
        var records = await after.Employees.Where(e => e.WorkEmail == email).OrderBy(e => e.Id).ToListAsync();
        Assert.Equal([EmploymentStatus.Terminated, EmploymentStatus.Active], records.Select(e => e.EmploymentStatus));
        Assert.NotEqual(records[0].EmployeeNumber, records[1].EmployeeNumber);
    }

    [DatabaseTheory]
    [InlineData(Roles.HROfficer)]
    [InlineData(Roles.Auditor)]
    public async Task OtherRoles_CannotDeleteOrRestore(string role)
    {
        var employee = await AddEmployeeAsync(await AddDepartmentAsync());
        var (client, _) = await SignedInAsync(role);

        Assert.DoesNotContain("Delete record", await client.GetStringAsync($"/Employees/Details/{employee}"));
        Assert.DoesNotContain("Deleted employees", await client.GetStringAsync("/Employees"));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/Employees/Deleted")).StatusCode);
        foreach (var url in new[] { $"/Employees/Delete/{employee}", $"/Employees/Restore/{employee}" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await PostFormAsync(client, "/Account/ChangePassword", url, [])).StatusCode);
        }
    }

    private static async Task<HttpResponseMessage> DeleteAsync(HttpClient client, int employeeId)
    {
        var url = $"/Employees/Delete/{employeeId}";
        return await PostFormAsync(client, url, url, new() { ["RowVersion"] = VersionIn(await client.GetStringAsync(url)) });
    }

    private static async Task<HttpResponseMessage> RestoreAsync(HttpClient client, int employeeId) =>
        await PostFormAsync(client, "/Employees/Deleted", $"/Employees/Restore/{employeeId}", new()
        {
            ["RowVersion"] = VersionIn(await DeletedRowAsync(client, employeeId)),
        });

    /// <summary>The table row that has the Restore button of this employee.</summary>
    private static async Task<string> DeletedRowAsync(HttpClient client, int employeeId)
    {
        var page = await HtmlAsync(await client.GetAsync("/Employees/Deleted"));
        return Assert.Single(page.Split("<tr>"), row => row.Contains($"\"/Employees/Restore/{employeeId}\""));
    }

    private static string VersionIn(string html) => WebUtility.HtmlDecode(RowVersionPattern().Match(html).Groups[1].Value);

    private async Task<(HttpClient Client, ApplicationUser User)> SignedInAsync(string role)
    {
        var user = await AddUserAsync(role);
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);
        return (client, user);
    }

    private async Task<Employee> LoadAsync(int id)
    {
        await using var db = database.CreateContext();
        return await db.Employees.IgnoreQueryFilters().Include(e => e.History).SingleAsync(e => e.Id == id);
    }

    private async Task<(int DepartmentId, int PositionId)> AddDepartmentAsync()
    {
        await using var db = database.CreateContext();
        var department = Department.Create(UniqueCode(), "Deletion department");
        db.Departments.Add(department);
        await db.SaveChangesAsync();
        var position = Position.Create(UniqueCode(), "Deletion position", departmentId: department.Id);
        db.Positions.Add(position);
        await db.SaveChangesAsync();
        return (department.Id, position.Id);
    }

    private async Task<int> AddEmployeeAsync(
        (int DepartmentId, int PositionId) home, int? managerId = null, string? userId = null, string? email = null)
    {
        await using var db = database.CreateContext();
        var number = UniqueCode();
        var employee = Employee.Create(
            number, "Sami", "User", email ?? $"{number}@test.local", HireDate,
            EmploymentStatus.Active, EmploymentType.FullTime, home.DepartmentId, home.PositionId, managerId);
        if (userId is not null)
        {
            employee.LinkUserAccount(userId);
        }

        db.Employees.Add(employee);
        await db.SaveChangesAsync();
        return employee.Id;
    }

    [GeneratedRegex("name=\"RowVersion\" value=\"([^\"]+)\"")]
    private static partial Regex RowVersionPattern();

    private static string UniqueCode() => $"D{Guid.NewGuid():N}"[..12].ToUpperInvariant();
}
