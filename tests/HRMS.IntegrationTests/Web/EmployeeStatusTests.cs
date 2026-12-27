using System.Net;
using System.Text.RegularExpressions;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Employees;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRMS.IntegrationTests.Web;

/// <summary>Activate, suspend, end service and renew the contract, and what each means for signing in.</summary>
[Collection(DatabaseCollection.Name)]
public partial class EmployeeStatusTests(TestDatabase database) : WebTest(checkSessionsOnEveryRequest: true)
{
    [DatabaseFact]
    public async Task SuspendedEmployee_IsSignedOut_AndComesBackWithTheSamePassword()
    {
        var home = await database.AddHomeAsync();
        var user = await AddUserAsync(Roles.Employee);
        var employee = await database.AddEmployeeAsync(home, userId: user.Id);
        var theirBrowser = NewClient();
        await SignInAsync(theirBrowser, user.Email!, Password);
        Assert.Equal(HttpStatusCode.OK, (await theirBrowser.GetAsync("/")).StatusCode);
        var officer = await SignedInAsync(Roles.HROfficer);

        await SaveAsync(officer, "Suspend", employee, new() { ["Reason"] = "Internal review" }, UserMessages.EmployeeSuspended);

        // The open session ends, and a new sign-in fails with the same message as a wrong password.
        AssertSentToLogin(await theirBrowser.GetAsync("/"));
        Assert.Contains(UserMessages.SignInFailed, await HtmlAsync(await SignInAsync(NewClient(), user.Email!, Password)));
        await using (var db = database.CreateContext())
        {
            var log = await db.AuditLogs.OrderBy(l => l.Id).LastAsync(l => l.EntityId == user.Id);
            Assert.Equal(("Auth.LoginBlocked", (string?)null), (log.Action, log.ActorUserId));
        }

        await SaveAsync(officer, "Activate", employee, [], UserMessages.EmployeeActivated);

        var again = NewClient();
        await SignInAsync(again, user.Email!, Password);
        Assert.Equal(HttpStatusCode.OK, (await again.GetAsync("/")).StatusCode);
        var saved = await LoadAsync(employee);
        Assert.Equal((EmploymentStatus.Active, (string?)null), (saved.EmploymentStatus, saved.SuspensionReason));
    }

    [DatabaseFact]
    public async Task Suspension_WithALastDay_EndsByItself()
    {
        var home = await database.AddHomeAsync();
        var officer = await SignedInAsync(Roles.HROfficer);
        var today = Services.GetRequiredService<CompanyClock>().Today;
        var (over, lastDay, open) = (
            await database.AddEmployeeAsync(home, status: EmploymentStatus.Probation),
            await database.AddEmployeeAsync(home),
            await database.AddEmployeeAsync(home));

        Assert.Contains(
            "cannot be before today",
            await RefusedAsync(officer, "Suspend", over, new() { ["Reason"] = "Review", ["LastDay"] = $"{today.AddDays(-1):yyyy-MM-dd}" }));
        foreach (var id in new[] { over, lastDay })
        {
            await SaveAsync(
                officer, "Suspend", id, new() { ["Reason"] = "Review", ["LastDay"] = $"{today:yyyy-MM-dd}" }, UserMessages.EmployeeSuspended);
        }

        await SaveAsync(officer, "Suspend", open, new() { ["Reason"] = "Review" }, UserMessages.EmployeeSuspended);
        Assert.Contains("<dt>Last day of suspension</dt>", await officer.GetStringAsync($"/Employees/Details/{over}"));
        await using (var db = database.CreateContext())
        {
            await db.Suspensions.Where(s => s.EmployeeId == over).ExecuteUpdateAsync(set => set
                .SetProperty(s => s.StartDate, today.AddDays(-9))
                .SetProperty(s => s.PlannedLastDay, today.AddDays(-3)));
        }

        using (var scope = Services.CreateScope())
        {
            var ends = scope.ServiceProvider.GetRequiredService<SuspensionEnds>();
            Assert.Equal(1, await ends.ReturnAllAsync(CancellationToken.None));
            Assert.Equal(0, await ends.ReturnAllAsync(CancellationToken.None));
        }

        Assert.Equal(EmploymentStatus.Probation, (await LoadAsync(over)).EmploymentStatus); // As before, not Active.
        Assert.Equal(EmploymentStatus.Suspended, (await LoadAsync(lastDay)).EmploymentStatus); // Today is still included.
        Assert.Equal(EmploymentStatus.Suspended, (await LoadAsync(open)).EmploymentStatus);
        await using (var db = database.CreateContext())
        {
            Assert.Equal(today.AddDays(-2), (await db.Suspensions.SingleAsync(s => s.EmployeeId == over)).EndedOn);
        }
    }

    [DatabaseFact]
    public async Task SuspendPage_OffersTheDismissal_WithTheReasonChosen()
    {
        var employee = await database.AddEmployeeAsync(await database.AddHomeAsync());
        var client = await SignedInAsync(Roles.HRManager);
        var address = $"/Employees/EndService/{employee}?reason=Dismissal";

        Assert.Contains($"href=\"{address}\"", await client.GetStringAsync($"/Employees/Suspend/{employee}"));
        Assert.Matches("<option (selected=\"selected\" value=\"Dismissal\"|value=\"Dismissal\" selected=\"selected\")", await client.GetStringAsync(address));
    }

    [DatabaseFact]
    public async Task EndService_HandsOverTheDepartment_AndClosesTheRecord()
    {
        var home = await database.AddHomeAsync();
        var user = await AddUserAsync(Roles.DepartmentManager);
        var head = await database.AddEmployeeAsync(home, userId: user.Id);
        var (first, second) = (await database.AddEmployeeAsync(home, head), await database.AddEmployeeAsync(home, head));
        await using (var db = database.CreateContext())
        {
            (await db.Departments.SingleAsync(d => d.Id == home.DepartmentId)).AssignManager(head);
            await db.SaveChangesAsync();
        }

        var client = await SignedInAsync(Roles.HRManager);
        var fields = new Dictionary<string, string>
        {
            ["Reason"] = "Resignation",
            ["LastWorkingDay"] = "2025-06-30",
            ["Note"] = "Moved abroad",
        };
        Assert.Contains(UserMessages.ReportsNeedAManager, await RefusedAsync(client, "EndService", head, fields));
        Assert.Equal(EmploymentStatus.Active, (await LoadAsync(head)).EmploymentStatus); // Nothing was saved.

        fields["ReportsManagerEmployeeId"] = $"{first}";
        await SaveAsync(client, "EndService", head, fields, UserMessages.ServiceEnded);

        var left = await LoadAsync(head);
        var lastDay = new DateOnly(2025, 6, 30);
        Assert.Equal(
            (EmploymentStatus.Terminated, lastDay, TerminationReason.Resignation, "Moved abroad"),
            (left.EmploymentStatus, left.EndDate, left.TerminationReason, left.TerminationNote));
        Assert.Equal(lastDay, Assert.Single(left.History).EndDate);
        Assert.Null((await LoadAsync(first)).ManagerEmployeeId);
        Assert.Equal(first, (await LoadAsync(second)).ManagerEmployeeId);
        await using (var db = database.CreateContext())
        {
            Assert.Null((await db.Departments.SingleAsync(d => d.Id == home.DepartmentId)).ManagerEmployeeId);
        }

        // Closed for good: no links, no pages, no sign-in.
        var profile = await HtmlAsync(await client.GetAsync($"/Employees/Details/{head}"));
        foreach (var page in new[] { "Activate", "Suspend", "EndService", "RenewContract", "Transfer", "Edit" })
        {
            Assert.DoesNotContain($"/Employees/{page}/{head}\"", profile);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/Employees/{page}/{head}")).StatusCode);
        }

        Assert.Contains(UserMessages.SignInFailed, await HtmlAsync(await SignInAsync(NewClient(), user.Email!, Password)));
    }

    [DatabaseFact]
    public async Task EndService_ChecksTheDateAndTheNote()
    {
        var employee = await database.AddEmployeeAsync(await database.AddHomeAsync());
        var client = await SignedInAsync(Roles.HROfficer);
        Dictionary<string, string> Fields(DateOnly day, string reason) =>
            new() { ["Reason"] = reason, ["LastWorkingDay"] = $"{day:yyyy-MM-dd}" };

        Assert.Contains("Please choose the reason.", await RefusedAsync(client, "EndService", employee, []));
        Assert.Contains(
            UserMessages.LastWorkingDayInFuture,
            await RefusedAsync(client, "EndService", employee, Fields(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(3), "Retirement")));
        Assert.Contains(
            "cannot be before the hire date",
            await RefusedAsync(client, "EndService", employee, Fields(TestData.HireDate.AddDays(-1), "Retirement")));
        Assert.Contains(
            UserMessages.TerminationNoteRequired, await RefusedAsync(client, "EndService", employee, Fields(TestData.HireDate, "Dismissal")));

        await SaveAsync(client, "EndService", employee, Fields(TestData.HireDate, "Retirement"), UserMessages.ServiceEnded);
    }

    [DatabaseFact]
    public async Task RenewContract_StartsFromOneYearLater_AndOnlyMovesForward()
    {
        var home = await database.AddHomeAsync();
        var end = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(20);
        var employee = await database.AddEmployeeAsync(home, contractEndDate: end);
        var client = await SignedInAsync(Roles.HROfficer);
        Dictionary<string, string> Fields(DateOnly date) => new() { ["NewContractEndDate"] = $"{date:yyyy-MM-dd}" };

        Assert.Contains(
            $"value=\"{end.AddYears(1):yyyy-MM-dd}\"", await client.GetStringAsync($"/Employees/RenewContract/{employee}"));
        Assert.Contains("must be after the current one", await RefusedAsync(client, "RenewContract", employee, Fields(end)));
        Assert.Contains(
            UserMessages.ContractEndDateTooFar, await RefusedAsync(client, "RenewContract", employee, Fields(end.AddYears(100))));

        await SaveAsync(client, "RenewContract", employee, Fields(end.AddYears(1)), UserMessages.ContractRenewed);

        Assert.Equal(end.AddYears(1), (await LoadAsync(employee)).ContractEndDate);

        // Without a contract end date there is nothing to renew.
        var permanent = await database.AddEmployeeAsync(home);
        Assert.Equal(
            $"/Employees/Details/{permanent}",
            (await client.GetAsync($"/Employees/RenewContract/{permanent}")).Headers.Location?.OriginalString);
        Assert.DoesNotContain("Renew contract", await client.GetStringAsync($"/Employees/Details/{permanent}"));
    }

    [DatabaseFact]
    public async Task Profile_OffersOnlyWhatFitsTheStatus()
    {
        var home = await database.AddHomeAsync();
        var client = await SignedInAsync(Roles.HROfficer);

        foreach (var (status, activate, suspend) in new[]
        {
            (EmploymentStatus.Probation, true, true), (EmploymentStatus.Active, false, true), (EmploymentStatus.Suspended, true, false),
        })
        {
            var employee = await database.AddEmployeeAsync(home, status: status);
            var profile = await client.GetStringAsync($"/Employees/Details/{employee}");

            Assert.Equal(activate, profile.Contains($"/Employees/Activate/{employee}\""));
            Assert.Equal(suspend, profile.Contains($"/Employees/Suspend/{employee}\""));
            Assert.Contains($"/Employees/EndService/{employee}\"", profile);
        }
    }

    [DatabaseFact]
    public async Task Change_IsRefused_WhenSomeoneSavedAfterThePageWasOpened()
    {
        var employee = await database.AddEmployeeAsync(await database.AddHomeAsync());
        var client = await SignedInAsync(Roles.HRManager);
        var opened = RowVersionPattern().Match(await HtmlAsync(await client.GetAsync($"/Employees/EndService/{employee}"))).Groups[1].Value;
        await SaveAsync(client, "Suspend", employee, new() { ["Reason"] = "Internal review" }, UserMessages.EmployeeSuspended);

        var url = $"/Employees/EndService/{employee}";
        var html = await HtmlAsync(await PostFormAsync(client, url, url, new()
        {
            ["Reason"] = "Retirement",
            ["LastWorkingDay"] = "2025-06-30",
            ["RowVersion"] = opened,
        }));

        Assert.Contains("Reload the latest information", html);
        Assert.Equal(EmploymentStatus.Suspended, (await LoadAsync(employee)).EmploymentStatus);
    }

    [DatabaseFact]
    public async Task HrUser_CannotSuspendOrEndTheirOwnService()
    {
        var user = await AddUserAsync(Roles.HRManager);
        var employee = await database.AddEmployeeAsync(await database.AddHomeAsync(), userId: user.Id);
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);

        Assert.Contains(
            UserMessages.OwnStatusChange, await RefusedAsync(client, "Suspend", employee, new() { ["Reason"] = "Mistake" }));
        Assert.Contains(
            UserMessages.OwnStatusChange,
            await RefusedAsync(client, "EndService", employee, new() { ["Reason"] = "Retirement", ["LastWorkingDay"] = "2025-06-30" }));
        Assert.Equal(EmploymentStatus.Active, (await LoadAsync(employee)).EmploymentStatus);
    }

    [DatabaseFact]
    public async Task HrUser_CannotRenewTheirOwnContract()
    {
        var user = await AddUserAsync(Roles.HROfficer);
        var end = TestData.Today.AddDays(20);
        var employee = await database.AddEmployeeAsync(await database.AddHomeAsync(), userId: user.Id, contractEndDate: end);
        var fields = new Dictionary<string, string> { ["NewContractEndDate"] = $"{end.AddYears(1):yyyy-MM-dd}" };

        Assert.Contains(UserMessages.OwnContractRenewal, await RefusedAsync(await SignedInAsync(user), "RenewContract", employee, fields));
        Assert.Equal(end, (await LoadAsync(employee)).ContractEndDate);

        await SaveAsync(await SignedInAsync(Roles.HROfficer), "RenewContract", employee, fields, UserMessages.ContractRenewed);
    }

    [DatabaseFact]
    public async Task HrUser_CannotConfirmTheirOwnProbation()
    {
        var user = await AddUserAsync(Roles.HROfficer);
        var employee = await database.AddEmployeeAsync(
            await database.AddHomeAsync(), userId: user.Id, status: EmploymentStatus.Probation);

        Assert.Contains(UserMessages.OwnActivation, await RefusedAsync(await SignedInAsync(user), "Activate", employee, []));
        Assert.Equal(EmploymentStatus.Probation, (await LoadAsync(employee)).EmploymentStatus);

        await SaveAsync(await SignedInAsync(Roles.HROfficer), "Activate", employee, [], UserMessages.EmployeeActivated);
    }

    [DatabaseTheory]
    [InlineData(Roles.Auditor)]
    [InlineData(Roles.DepartmentManager)]
    public async Task OtherRoles_CannotChangeTheStatus(string role)
    {
        var client = await SignedInAsync(role);

        foreach (var page in new[] { "Activate", "Suspend", "EndService", "RenewContract" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/Employees/{page}/1")).StatusCode);
            Assert.Equal(
                HttpStatusCode.Forbidden,
                (await PostFormAsync(client, "/Account/ChangePassword", $"/Employees/{page}/1", [])).StatusCode);
        }
    }

    private static void AssertSentToLogin(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Account/Login", response.Headers.Location!.PathAndQuery);
    }

    /// <summary>Opens the page, sends the form, and expects the profile with the success message.</summary>
    private static async Task SaveAsync(
        HttpClient client, string page, int employeeId, Dictionary<string, string> fields, string successMessage)
    {
        var response = await SendAsync(client, page, employeeId, fields);
        Assert.Equal($"/Employees/Details/{employeeId}", response.Headers.Location?.OriginalString);
        Assert.Contains(successMessage, await HtmlAsync(await client.GetAsync($"/Employees/Details/{employeeId}")));
    }

    private static async Task<string> RefusedAsync(
        HttpClient client, string page, int employeeId, Dictionary<string, string> fields)
    {
        var response = await SendAsync(client, page, employeeId, fields);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); // The same form again.
        return await HtmlAsync(response);
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, string page, int employeeId, Dictionary<string, string> fields)
    {
        var url = $"/Employees/{page}/{employeeId}";
        fields["RowVersion"] = RowVersionPattern().Match(await HtmlAsync(await client.GetAsync(url))).Groups[1].Value;
        return await PostFormAsync(client, url, url, fields);
    }

    private async Task<Employee> LoadAsync(int id)
    {
        await using var db = database.CreateContext();
        return await db.Employees.Include(e => e.History).SingleAsync(e => e.Id == id);
    }

    [GeneratedRegex("name=\"RowVersion\" value=\"([^\"]+)\"")]
    private static partial Regex RowVersionPattern();
}
