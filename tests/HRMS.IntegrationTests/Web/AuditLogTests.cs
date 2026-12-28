using System.Net;
using System.Text.RegularExpressions;

using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Audit;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Web;

/// <summary>The audit log pages: who opens them, what each role sees, and the recent HR activity on the dashboard.</summary>
[Collection(DatabaseCollection.Name)]
public partial class AuditLogTests(TestDatabase database) : WebTest
{
    [DatabaseTheory]
    [InlineData(Roles.SystemAdministrator, HttpStatusCode.OK)]
    [InlineData(Roles.HRManager, HttpStatusCode.OK)]
    [InlineData(Roles.Auditor, HttpStatusCode.OK)]
    [InlineData(Roles.HROfficer, HttpStatusCode.Forbidden)]
    [InlineData(Roles.DepartmentManager, HttpStatusCode.Forbidden)]
    [InlineData(Roles.Employee, HttpStatusCode.Forbidden)]
    public async Task OnlyTheRolesWithTheAuditLog_OpenIt(string role, HttpStatusCode expected)
    {
        var id = await AddAsync("Department.Created", "Department", "0", null, new DateTime(2011, 1, 1, 8, 0, 0, DateTimeKind.Utc));
        var client = await SignedInAsync(role);

        Assert.Equal(expected, (await client.GetAsync("/AuditLog")).StatusCode);
        Assert.Equal(expected, (await client.GetAsync($"/AuditLog/Details/{id}")).StatusCode);
    }

    [DatabaseFact]
    public async Task HrManager_SeesNoAccountsAndSignIns_ButTheAuditorAndTheAdminDo()
    {
        var day = new DateTime(2012, 5, 4, 8, 0, 0, DateTimeKind.Utc);
        var signIn = await AddAsync("Auth.LoginFailed", "User", null, null, day, AuditOutcome.Failure);
        var refused = await AddAsync("Auth.AccessDenied", "Page", "/Users", null, day.AddMinutes(1), AuditOutcome.Failure);
        await AddAsync("Position.Deleted", "Position", "0", null, day.AddMinutes(2));

        var hr = await SignedInAsync(Roles.HRManager);
        Assert.Equal(["Position deleted"], Titles(await ListAsync(hr, "2012-05-04", "2012-05-04")));
        Assert.Empty(Titles(await ListAsync(hr, "2012-05-04", "2012-05-04", "&kind=Accounts")));
        Assert.Equal(HttpStatusCode.NotFound, (await hr.GetAsync($"/AuditLog/Details/{signIn}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await hr.GetAsync($"/AuditLog/Details/{refused}")).StatusCode);

        foreach (var role in new[] { Roles.Auditor, Roles.SystemAdministrator })
        {
            var client = await SignedInAsync(role);
            Assert.Equal(
                ["Position deleted", "Page refused", "Sign-in failed"],
                Titles(await ListAsync(client, "2012-05-04", "2012-05-04")));
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/AuditLog/Details/{signIn}")).StatusCode);
        }
    }

    [DatabaseFact]
    public async Task Details_ShowNamesAndReadableValues_ButTheAdminSeesOnlyTheFields()
    {
        var home = await database.AddHomeAsync("Old unit");
        var next = await database.AddHomeAsync("New unit");
        var employee = await database.AddEmployeeAsync(home, firstName: "Dana");
        var id = await AddAsync(
            "Employee.Updated", "Employee", employee.ToString(), null, new DateTime(2013, 7, 1, 5, 30, 0, DateTimeKind.Utc),
            json: $$"""
                {"DepartmentId":{"old":{{home.DepartmentId}},"new":{{next.DepartmentId}} },"EmploymentType":{"old":"FullTime","new":"PartTime"},
                 "ContractEndDate":{"old":null,"new":"2027-03-01"},"Phone":{"old":"[hidden]","new":"[hidden]"} }
                """);

        var html = await DetailsAsync(Roles.HRManager, id);
        Assert.Contains("Employee changed", html);
        Assert.Contains("Dana User", html);
        Assert.Contains("01/07/2013, 08:30", html); // Company time.
        Assert.Equal(
            ["Department|Old unit|New unit", "Employment type|Full time|Part time", "Contract end date|None|01/03/2027", "Phone|Hidden|Hidden"],
            Changes(html));

        var forAdmin = await DetailsAsync(Roles.SystemAdministrator, id);
        Assert.Contains("Department, Employment type, Contract end date, Phone", forAdmin);
        Assert.DoesNotContain("New unit", forAdmin);
        Assert.DoesNotContain("01/03/2027", forAdmin);

        // Accounts and work settings are the Admin's own work.
        var role = await AddAsync(
            "User.RoleChanged", "User", null, null, new DateTime(2013, 7, 2, 5, 0, 0, DateTimeKind.Utc),
            json: """{"Role":{"old":"Employee","new":"HROfficer"}}""");
        Assert.Equal(["Role|Employee|HR Officer"], Changes(await DetailsAsync(Roles.SystemAdministrator, role)));

        var settings = await AddAsync(
            "WorkSettings.Updated", "WorkSettings", "1", null, new DateTime(2013, 7, 3, 5, 0, 0, DateTimeKind.Utc),
            json: """{"WorkStart":{"old":"08:00:00","new":"09:30:00"}}""");
        Assert.Equal(["Work start|08:00|09:30"], Changes(await DetailsAsync(Roles.SystemAdministrator, settings)));
    }

    [DatabaseFact]
    public async Task Filters_FindEntriesByPersonKindResultAndCompanyDay()
    {
        var home = await database.AddHomeAsync();
        var user = await AddUserAsync(Roles.HROfficer);
        await database.AddEmployeeAsync(home, userId: user.Id, firstName: "Salma");
        await database.AddEmployeeAsync(home, firstName: "Salma"); // Without an account, like the actions of the system.
        var gone = """{"Date":{"old":"2014-08-05","new":null},"NameEn":{"old":"Closed day","new":null}}""";

        await AddAsync("Department.Created", "Department", home.DepartmentId.ToString(), user.Id, Utc(2, 20, 59)); // 23:59 in Amman.
        await AddAsync("PublicHoliday.Deleted", "PublicHoliday", "987654", user.Id, Utc(2, 21, 0), json: gone);
        await AddAsync("Auth.PasswordChangeFailed", "User", user.Id, user.Id, Utc(3, 8, 0), AuditOutcome.Failure);
        await AddAsync("Suspension.Updated", "Suspension", "987654", null, Utc(3, 9, 0), source: AuditSource.System);
        var auditor = await SignedInAsync(Roles.Auditor);

        var day = await ListAsync(auditor, "2014-08-03", "2014-08-03");
        Assert.Equal(["Suspension changed", "Password change failed", "Public holiday deleted"], Titles(day));
        Assert.Contains("Closed day", day); // The holiday is gone, its name is in the entry.
        Assert.Contains("System", day);

        Assert.Equal(["Password change failed", "Public holiday deleted", "Department added"], Titles(await FindAsync("&doneBy=salma")));
        Assert.Equal(3, Titles(await FindAsync($"&doneBy={user.Email}")).Count);
        Assert.Equal(["Password change failed"], Titles(await FindAsync("&outcome=Failure")));
        Assert.Equal(["Department added"], Titles(await FindAsync("&kind=Organization")));
        Assert.Equal(["Public holiday deleted"], Titles(await FindAsync("&kind=Settings&doneBy=Salma+User")));

        Task<string> FindAsync(string filters) => ListAsync(auditor, "2014-08-01", "2014-08-31", filters);

        static DateTime Utc(int day, int hour, int minute) => new(2014, 8, day, hour, minute, 0, DateTimeKind.Utc);
    }

    [DatabaseFact]
    public async Task LongList_HasPages_AndKeepsTheFilters()
    {
        for (var minute = 0; minute < 21; minute++)
        {
            await AddAsync("Department.Updated", "Department", "0", null, new DateTime(2015, 1, 5, 8, minute, 0, DateTimeKind.Utc));
        }

        var client = await SignedInAsync(Roles.HRManager);
        var first = await ListAsync(client, "2015-01-05", "2015-01-05", "&kind=Organization");

        Assert.Equal(20, Titles(first).Count);
        Assert.Contains("21 entries on 05/01/2015", first);
        var next = NextPattern().Match(first).Groups[1].Value;
        Assert.Contains("kind=Organization", next);
        Assert.Single(Titles(await HtmlAsync(await client.GetAsync(next))));
    }

    [DatabaseFact]
    public async Task Dashboard_ShowsTheLastHrActivity_OnlyWithTheAuditLogPermission()
    {
        var home = await database.AddHomeAsync("Finance team");
        var user = await AddUserAsync(Roles.HRManager);
        await database.AddEmployeeAsync(home, userId: user.Id, firstName: "Rana");
        var maha = await database.AddEmployeeAsync(home, firstName: "Maha");
        await database.AddLeaveAsync(maha, TestData.Today.AddDays(30), TestData.Today.AddDays(31), isApproved: false);
        await using (var db = database.CreateContext())
        {
            var request = await db.LeaveRequests.SingleAsync(r => r.EmployeeId == maha);
            var now = DateTime.UtcNow.AddHours(1); // After everything the other tests write.

            await AddAsync("LeaveRequest.Updated", "LeaveRequest", request.Id.ToString(), user.Id, now,
                json: """{"Status":{"old":"PendingHr","new":"Approved"}}""");
            await AddAsync("Employee.Updated", "Employee", maha.ToString(), user.Id, now.AddSeconds(1),
                json: """{"EmploymentStatus":{"old":"Active","new":"Suspended"}}""");
            await AddAsync("Suspension.Created", "Suspension", "987654", user.Id, now.AddSeconds(2));
            await AddAsync("AttendanceSession.Created", "AttendanceSession", "987654", user.Id, now.AddSeconds(3));
            await AddAsync("Auth.LoggedOut", "User", user.Id, user.Id, now.AddSeconds(4));
            await AddAsync("Department.Updated", "Department", home.DepartmentId.ToString(), user.Id, now.AddSeconds(5));
        }

        var html = await HtmlAsync(await (await SignedInAsync(user)).GetAsync("/Dashboard"));
        var lines = ActivityPattern().Matches(html).Select(match => match.Groups[1].Value).ToList();
        Assert.Equal(5, lines.Count);
        Assert.Equal(
            [
                "Rana User changed the department Finance team",
                "Rana User suspended Maha User",
                "Rana User approved the leave of Maha User",
            ],
            lines.Take(3));

        Assert.Contains("Recent HR activity", await (await SignedInAsync(Roles.Auditor)).GetStringAsync("/Dashboard"));
        Assert.DoesNotContain("Recent HR activity", await (await SignedInAsync(Roles.HROfficer)).GetStringAsync("/Dashboard"));
        Assert.DoesNotContain("Recent HR activity", await (await SignedInAsync(Roles.DepartmentManager)).GetStringAsync("/Dashboard"));
    }

    private async Task<int> AddAsync(
        string action,
        string entity,
        string? entityId,
        string? actor,
        DateTime time,
        AuditOutcome outcome = AuditOutcome.Success,
        AuditSource source = AuditSource.Web,
        string? json = null)
    {
        await using var db = database.CreateContext();
        var log = AuditLog.Record(actor, action, entity, entityId, time, outcome, source, "test", json);
        db.AuditLogs.Add(log);
        await db.SaveChangesAsync();
        return log.Id;
    }

    private async Task<string> DetailsAsync(string role, int id) =>
        await HtmlAsync(await (await SignedInAsync(role)).GetAsync($"/AuditLog/Details/{id}"));

    private static async Task<string> ListAsync(HttpClient client, string from, string to, string filters = "") =>
        await HtmlAsync(await client.GetAsync($"/AuditLog?from={from}&to={to}{filters}"));

    private static List<string> Titles(string html) =>
        [.. TitlePattern().Matches(html).Select(match => match.Groups[1].Value)];

    private static List<string> Changes(string html) =>
        [.. ChangePattern().Matches(html).Select(row => string.Join('|', row.Groups.Values.Skip(1).Select(cell => cell.Value)))];

    [GeneratedRegex("class=\"stacked-title\"><a [^>]*>([^<]+)</a>")]
    private static partial Regex TitlePattern();

    [GeneratedRegex("<td class=\"stacked-title\">([^<]+)</td>\\s*<td class=\"wide-only text-break\">([^<]+)</td>\\s*<td class=\"wide-only text-break\">([^<]+)</td>")]
    private static partial Regex ChangePattern();

    [GeneratedRegex("<a [^>]*href=\"/AuditLog/Details/\\d+\"[^>]*>([^<]+)</a>\\s*<time")]
    private static partial Regex ActivityPattern();

    [GeneratedRegex("href=\"(/AuditLog\\?[^\"]*page=2)\"")]
    private static partial Regex NextPattern();
}
