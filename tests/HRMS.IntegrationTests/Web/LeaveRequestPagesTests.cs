using System.Net;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.LeaveManagement;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRMS.IntegrationTests.Web;

/// <summary>The leave request form on the home page and the employee's own requests. The rules are tested in MyLeaveRequestsTests.</summary>
[Collection(DatabaseCollection.Name)]
public class LeaveRequestPagesTests(TestDatabase database) : WebTest
{
    /// <summary>A Sunday in the next days.</summary>
    private DateOnly Sunday
    {
        get
        {
            var today = Services.GetRequiredService<CompanyClock>().Today;
            return today.AddDays(7 - (int)today.DayOfWeek);
        }
    }

    [DatabaseFact]
    public async Task Employee_SubmitsEditsAndCancels()
    {
        var client = await SignedInEmployeeAsync(Roles.Employee);
        var type = await AddTypeAsync();
        Assert.Contains("You have not requested any leave yet.", await client.GetStringAsync("/"));

        var submitted = await SubmitAsync(client, type, Sunday);
        Assert.Equal("/", submitted.Headers.Location?.OriginalString);
        var home = await client.GetStringAsync("/");
        Assert.Contains("Your leave request for 1 working day has been submitted.", home);
        Assert.Contains("Waiting for HR", home);
        var id = (await FindAsync(type.Id)).Id;
        Assert.Contains($"href=\"/LeaveRequests/Details/{id}\"", home);

        var edit = $"/LeaveRequests/Edit/{id}";
        var fields = Fields(type.Id, Sunday);
        fields["Reason"] = "Family visit";
        fields["RowVersion"] = VersionIn(await client.GetStringAsync(edit), "RowVersion");
        Assert.Equal($"/LeaveRequests/Details/{id}", (await PostFormAsync(client, edit, edit, fields)).Headers.Location?.OriginalString);
        Assert.Contains("Family visit", await client.GetStringAsync($"/LeaveRequests/Details/{id}"));

        var cancel = $"/LeaveRequests/Cancel/{id}";
        var version = VersionIn(await client.GetStringAsync(cancel), "rowVersion");
        await PostFormAsync(client, cancel, cancel, new() { ["rowVersion"] = version });
        var details = await client.GetStringAsync($"/LeaveRequests/Details/{id}");
        Assert.Contains(UserMessages.LeaveRequestCancelled, details);
        Assert.DoesNotContain(edit, details);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync(edit)).StatusCode);
        Assert.Contains("Cancelled", await client.GetStringAsync("/LeaveRequests"));
    }

    [DatabaseFact]
    public async Task Problems_AppearNextToTheirField_AndTheFormKeepsItsValues()
    {
        var client = await SignedInEmployeeAsync(Roles.Employee);
        var type = await AddTypeAsync();

        var empty = await HtmlAsync(await PostFormAsync(client, "/", "/Home/RequestLeave", new() { ["LeaveTypeId"] = $"{type.Id}" }));
        Assert.Contains("Please enter the first day.", empty);
        Assert.Contains("Please enter the last day.", empty);

        var fields = Fields(type.Id, Sunday);
        fields["EndDate"] = $"{Sunday.AddDays(-1):yyyy-MM-dd}";
        fields["Reason"] = "Trip";
        var html = await HtmlAsync(await PostFormAsync(client, "/", "/Home/RequestLeave", fields));
        Assert.Contains($"data-valmsg-for=\"EndDate\" data-valmsg-replace=\"true\">{UserMessages.LeaveEndBeforeStart}", html);
        Assert.Contains("value=\"Trip\"", html);
        Assert.Contains("Attendance", html); // The rest of the home page is still there.
    }

    [DatabaseFact]
    public async Task RequestOfSomeoneElse_IsNotFound_EvenForTheHrManager()
    {
        var owner = await SignedInEmployeeAsync(Roles.Employee);
        var type = await AddTypeAsync();
        await SubmitAsync(owner, type, Sunday);
        var id = (await FindAsync(type.Id)).Id;

        foreach (var role in new[] { Roles.Employee, Roles.HRManager })
        {
            var other = await SignedInEmployeeAsync(role);
            foreach (var page in new[] { "Details", "Edit", "Cancel" })
            {
                Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/LeaveRequests/{page}/{id}")).StatusCode);
            }

            Assert.Equal(HttpStatusCode.NotFound,
                (await PostFormAsync(other, "/", $"/LeaveRequests/Edit/{id}", Fields(type.Id, Sunday))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound,
                (await PostFormAsync(other, "/", $"/LeaveRequests/Cancel/{id}", new() { ["rowVersion"] = "AAAAAAAAB9E=" })).StatusCode);
        }

        Assert.Equal(LeaveRequestStatus.PendingHr, (await FindAsync(type.Id)).Status);
    }

    [DatabaseTheory]
    [InlineData(Roles.Auditor)]
    [InlineData(Roles.SystemAdministrator)]
    public async Task RolesWithoutLeave_HaveNoForm(string role)
    {
        var client = await SignedInEmployeeAsync(role);
        var type = await AddTypeAsync();

        Assert.DoesNotContain("Request leave", await client.GetStringAsync("/"));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/LeaveRequests")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SubmitAsync(client, type, Sunday)).StatusCode);
    }

    private async Task<HttpClient> SignedInEmployeeAsync(string role)
    {
        var (client, user) = await AddSignedInUserAsync(role);
        await database.AddEmployeeAsync(await database.AddHomeAsync(), userId: user.Id);
        return client;
    }

    private static Task<HttpResponseMessage> SubmitAsync(HttpClient client, LeaveType type, DateOnly day) =>
        PostFormAsync(client, "/", "/Home/RequestLeave", Fields(type.Id, day));

    private static Dictionary<string, string> Fields(int typeId, DateOnly day) => new()
    {
        ["LeaveTypeId"] = $"{typeId}",
        ["StartDate"] = $"{day:yyyy-MM-dd}",
        ["EndDate"] = $"{day:yyyy-MM-dd}",
    };

    private async Task<LeaveType> AddTypeAsync()
    {
        await using var db = database.CreateContext();
        var type = LeaveType.Create($"Type {TestData.UniqueCode()}", null, false, false, 0, false);
        db.LeaveTypes.Add(type);
        await db.SaveChangesAsync();
        return type;
    }

    private async Task<LeaveRequest> FindAsync(int typeId)
    {
        await using var db = database.CreateContext();
        return await db.LeaveRequests.SingleAsync(r => r.LeaveTypeId == typeId);
    }

    private static string VersionIn(string html, string name) =>
        WebUtility.HtmlDecode(html.Split($"name=\"{name}\" value=\"")[1].Split('"')[0]);
}
