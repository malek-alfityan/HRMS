using System.Net;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Attendance;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Web;

/// <summary>The attendance card on the home page. The rules themselves are tested in MyAttendanceTests.</summary>
[Collection(DatabaseCollection.Name)]
public class HomeAttendanceTests(TestDatabase database) : WebTest
{
    [DatabaseFact]
    public async Task Employee_ChecksInAndOut_AndTheRecordCanNoLongerBeDeleted()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.Employee);
        var employee = await database.AddEmployeeAsync(await database.AddHomeAsync(), userId: user.Id);
        Assert.Contains("Not checked in", await HomeAsync(client));

        await PostAsync(client, "/Home/CheckIn");

        var checkedIn = await HomeAsync(client);
        Assert.Contains(UserMessages.CheckedIn, checkedIn);
        Assert.Contains("action=\"/Home/CheckOut\"", checkedIn);
        Assert.Contains("In progress", checkedIn);
        Assert.Contains(UserMessages.AlreadyCheckedIn, await HtmlAsync(await PostAsync(client, "/Home/CheckIn")));

        await PostAsync(client, "/Home/CheckOut");

        var checkedOut = await HomeAsync(client);
        Assert.Contains(UserMessages.CheckedOut, checkedOut);
        Assert.Contains("action=\"/Home/CheckIn\"", checkedOut);
        Assert.Contains("Total today", checkedOut);
        Assert.Contains(UserMessages.NotCheckedIn, await HtmlAsync(await PostAsync(client, "/Home/CheckOut")));

        await using var db = database.CreateContext();
        var session = await db.AttendanceSessions.SingleAsync(s => s.EmployeeId == employee);
        Assert.Equal((AttendanceStatus.Complete, AttendanceSource.Employee), (session.Status, session.Source));
        Assert.Equal(
            ["AttendanceSession.Created", "AttendanceSession.Updated"],
            await db.AuditLogs.Where(l => l.ActorUserId == user.Id && l.EntityName == nameof(AttendanceSession))
                .OrderBy(l => l.Id).Select(l => l.Action).ToListAsync());

        var hr = await SignedInAsync(Roles.HRManager);
        var page = await HtmlAsync(await hr.GetAsync($"/Employees/Delete/{employee}"));
        var version = page.Split("name=\"RowVersion\" value=\"")[1].Split('"')[0];
        var delete = await PostFormAsync(
            hr, $"/Employees/Delete/{employee}", $"/Employees/Delete/{employee}", new() { ["RowVersion"] = version });
        Assert.Contains(UserMessages.EmployeeWithRecordsDelete, await HtmlAsync(delete));
        Assert.True(await db.Employees.AnyAsync(e => e.Id == employee));
    }

    [DatabaseFact]
    public async Task AccountWithoutEmployeeRecord_CannotCheckIn()
    {
        var client = await SignedInAsync(Roles.Auditor);

        Assert.Contains("Choose a section from the menu", await HomeAsync(client));
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(client, "/Home/CheckIn")).StatusCode);
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string url) => PostFormAsync(client, "/", url, []);

    private static async Task<string> HomeAsync(HttpClient client) => await HtmlAsync(await client.GetAsync("/"));
}
