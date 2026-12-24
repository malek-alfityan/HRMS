using System.Net;
using System.Text.RegularExpressions;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Web;

/// <summary>
/// One employee from the first day to the last, and back again. HR, the Admin and the employee each use their own
/// pages, so this shows that the modules work together and not only one by one.
/// </summary>
[Collection(DatabaseCollection.Name)]
public partial class EmployeeStoryTests(TestDatabase database) : WebTest(checkSessionsOnEveryRequest: true)
{
    private const string Temporary = "Temporary_Pass2!";
    private const string SecondTemporary = "Temporary_Pass3!";

    [DatabaseFact]
    public async Task Employee_FromTheFirstDayToTheReturn()
    {
        await AddUserAsync(Roles.Employee); // Creates the role.
        var (support, sales) = (await database.AddHomeAsync("Story support"), await database.AddHomeAsync("Story sales"));
        var salesManager = await database.AddEmployeeAsync(sales, firstName: "Maha");
        var (hr, hrUser) = await AddSignedInUserAsync(Roles.HRManager);
        var (admin, adminUser) = await AddSignedInUserAsync(Roles.SystemAdministrator);
        var email = $"{Guid.NewGuid():N}@test.local";

        // HR adds the employee, and the Admin gives them an account.
        var first = await HireAsync(hr, email, support, "2025-01-05");
        var created = await PostFormAsync(admin, "/Users/Create", "/Users/Create", new()
        {
            ["EmployeeId"] = $"{first}",
            ["Role"] = Roles.Employee,
            ["Email"] = email,
            ["TemporaryPassword"] = Temporary,
        });
        var account = created.Headers.Location!.OriginalString.Split('/')[^1];

        // The first sign-in asks for a new password.
        var employee = NewClient();
        await SignInAsync(employee, email, Temporary);
        await ChoosePasswordAsync(employee, Temporary, Password);
        Assert.Contains("Story support", await employee.GetStringAsync("/MyProfile"));
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync("/Employees/Create")).StatusCode);

        // A transfer shows on the employee's own page, with the history.
        await ChangeAsync(hr, "Transfer", first, new()
        {
            ["Reason"] = "Transfer",
            ["EffectiveDate"] = "2025-04-01",
            ["DepartmentId"] = $"{sales.DepartmentId}",
            ["PositionId"] = $"{sales.PositionId}",
            ["ManagerEmployeeId"] = $"{salesManager}",
        });
        var profile = await employee.GetStringAsync("/MyProfile");
        Assert.Contains("<dd>Story sales</dd>", profile);
        Assert.Contains("<td>Story support</td>", profile);
        Assert.Contains("Maha User", profile);

        // A suspension closes the system until HR ends it.
        await ChangeAsync(hr, "Suspend", first, new() { ["Reason"] = "Internal review" });
        Assert.Equal(HttpStatusCode.Redirect, (await employee.GetAsync("/MyProfile")).StatusCode);
        await AssertCannotSignInAsync(email, Password);
        await ChangeAsync(hr, "Activate", first, []);
        employee = NewClient();
        await SignInAsync(employee, email, Password);
        Assert.Equal(HttpStatusCode.OK, (await employee.GetAsync("/MyProfile")).StatusCode);

        // The service ends, and the access with it.
        await ChangeAsync(hr, "EndService", first, new()
        {
            ["Reason"] = "Resignation",
            ["LastWorkingDay"] = "2025-08-31",
            ["Note"] = "Moved abroad",
        });
        Assert.Equal(HttpStatusCode.Redirect, (await employee.GetAsync("/MyProfile")).StatusCode);
        await AssertCannotSignInAsync(email, Password);

        // The employee returns: a new record, the same email and the same account.
        var second = await HireAsync(hr, email, support, "2025-11-02");
        var linked = await PostFormAsync(admin, $"/Users/Manage/{account}", $"/Users/Link/{account}", new()
        {
            ["EmployeeId"] = $"{second}",
            ["LinkPassword"] = SecondTemporary,
        });
        Assert.Equal(HttpStatusCode.Redirect, linked.StatusCode);
        employee = NewClient();
        await SignInAsync(employee, email, SecondTemporary);
        await ChoosePasswordAsync(employee, SecondTemporary, Password);
        profile = await employee.GetStringAsync("/MyProfile");
        Assert.Contains("2 November 2025", profile);
        Assert.DoesNotContain("Story sales", profile); // The first service stays on the first record.

        await using var db = database.CreateContext();
        Assert.Equal(
            [EmploymentStatus.Terminated, EmploymentStatus.Active],
            await db.Employees.Where(e => e.WorkEmail == email).OrderBy(e => e.Id).Select(e => e.EmploymentStatus).ToListAsync());

        // The audit log names who did each step.
        var logs = await db.AuditLogs
            .Where(l => (l.EntityName == nameof(Employee) && l.EntityId == $"{first}") || (l.EntityName == "User" && l.EntityId == account))
            .ToListAsync();
        Assert.All(logs.Where(l => l.Action is "User.Created" or "User.Linked"), l => Assert.Equal(adminUser.Id, l.ActorUserId));
        Assert.Equal(1, logs.Count(l => l.Action == "Employee.Created" && l.ActorUserId == hrUser.Id));
        Assert.Equal(4, logs.Count(l => l.Action == "Employee.Updated" && l.ActorUserId == hrUser.Id));
    }

    private static async Task<int> HireAsync(HttpClient hr, string email, TestHome home, string hireDate)
    {
        var response = await PostFormAsync(hr, "/Employees/Create", "/Employees/Create", new()
        {
            ["FirstNameEn"] = "Huda",
            ["LastNameEn"] = "Story",
            ["WorkEmail"] = email,
            ["EmploymentType"] = "FullTime",
            ["HireDate"] = hireDate,
            ["Status"] = "Active",
            ["DepartmentId"] = $"{home.DepartmentId}",
            ["PositionId"] = $"{home.PositionId}",
        });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return int.Parse(response.Headers.Location!.OriginalString.Split('/')[^1]);
    }

    private static async Task ChangeAsync(HttpClient hr, string page, int employeeId, Dictionary<string, string> fields)
    {
        var url = $"/Employees/{page}/{employeeId}";
        fields["RowVersion"] = RowVersionPattern().Match(await HtmlAsync(await hr.GetAsync(url))).Groups[1].Value;
        var response = await PostFormAsync(hr, url, url, fields);
        Assert.Equal((page, $"/Employees/Details/{employeeId}"), (page, response.Headers.Location?.OriginalString));
    }

    private static async Task ChoosePasswordAsync(HttpClient client, string current, string next)
    {
        var response = await PostFormAsync(client, "/Account/ChangePassword", "/Account/ChangePassword", new()
        {
            ["CurrentPassword"] = current,
            ["NewPassword"] = next,
            ["ConfirmPassword"] = next,
        });
        Assert.Equal("/", response.Headers.Location?.OriginalString);
    }

    private async Task AssertCannotSignInAsync(string email, string password) =>
        Assert.Contains(UserMessages.SignInFailed, await HtmlAsync(await SignInAsync(NewClient(), email, password)));

    [GeneratedRegex("name=\"RowVersion\" value=\"([^\"]+)\"")]
    private static partial Regex RowVersionPattern();
}
