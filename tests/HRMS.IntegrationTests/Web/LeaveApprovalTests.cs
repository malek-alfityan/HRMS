using System.Net;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.Notifications.Contracts;
using HRMS.Domain.Attendance;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Identity;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRMS.IntegrationTests.Web;

/// <summary>Who decides on a leave request, and what the decision does (UC-20, UC-21), from page to database.</summary>
[Collection(DatabaseCollection.Name)]
public class LeaveApprovalTests(TestDatabase database) : WebTest
{
    /// <summary>A Sunday, always in the future.</summary>
    private DateOnly Sunday
    {
        get
        {
            var today = Services.GetRequiredService<CompanyClock>().Today;
            return today.AddDays(7 - (int)today.DayOfWeek);
        }
    }

    [DatabaseFact]
    public async Task ManagerThenHr_Approve_AndTheBalanceIsDeductedOnce()
    {
        var home = await database.AddHomeAsync();
        var manager = await AddPersonAsync(Roles.DepartmentManager, home);
        var employee = await AddPersonAsync(Roles.Employee, home, manager);
        var officer = await AddPersonAsync(Roles.HROfficer, await database.AddHomeAsync());
        var type = await AddTypeAsync(employee, balance: 5);
        var id = await SubmitAsync(employee, type, Sunday);

        Assert.Equal([NotificationKeys.LeaveWaiting], await NotificationsAsync(manager, id));
        Assert.Empty(await NotificationsAsync(officer, id));
        Assert.Contains("Waiting for your approval", await manager.Client.GetStringAsync("/"));
        var page = await manager.Client.GetStringAsync(Details(id));
        Assert.Contains("5 days left, 4 after this leave", page);
        Assert.Equal(HttpStatusCode.OK, (await officer.Client.GetAsync(Details(id))).StatusCode);
        Assert.Contains(UserMessages.LeaveNotWaiting, await HtmlAsync(await DecideAsync(officer, id, "Approve"))); // Not HR's turn.

        Assert.Equal("/LeaveApprovals", (await DecideAsync(manager, id, "Approve")).Headers.Location?.OriginalString);

        Assert.Equal((LeaveRequestStatus.PendingHr, 0m), (await StatusAsync(id), await UsedDaysAsync(type)));
        Assert.Equal([NotificationKeys.LeaveWaiting], await NotificationsAsync(officer, id));
        Assert.Contains(UserMessages.LeaveNotWaiting, await HtmlAsync(await DecideAsync(manager, id, "Approve")));

        await DecideAsync(officer, id, "Approve", "Enjoy");

        Assert.Equal((LeaveRequestStatus.Approved, 1m), (await StatusAsync(id), await UsedDaysAsync(type)));
        Assert.Equal([NotificationKeys.OwnLeaveApproved], await NotificationsAsync(employee, id));
        var own = await employee.Client.GetStringAsync($"/LeaveRequests/Details/{id}");
        Assert.Contains("Direct manager", own);
        Assert.Contains("Enjoy", own);
        Assert.Contains("Past decisions", await manager.Client.GetStringAsync("/LeaveApprovals"));
        Assert.Contains(UserMessages.LeaveNotWaiting, await HtmlAsync(await DecideAsync(officer, id, "Approve")));
        Assert.Equal(1m, await UsedDaysAsync(type));
    }

    [DatabaseFact]
    public async Task Rejection_NeedsAReason_ThatTheEmployeeCanRead()
    {
        var home = await database.AddHomeAsync();
        var manager = await AddPersonAsync(Roles.DepartmentManager, home);
        var employee = await AddPersonAsync(Roles.Employee, home, manager);
        var type = await AddTypeAsync(employee, balance: 5);
        var id = await SubmitAsync(employee, type, Sunday);

        var html = await HtmlAsync(await DecideAsync(manager, id, "Reject"));
        Assert.Contains(UserMessages.LeaveRejectionReasonRequired, html);
        Assert.Equal(LeaveRequestStatus.PendingManager, await StatusAsync(id));

        await DecideAsync(manager, id, "Reject", "Busy period");

        Assert.Equal((LeaveRequestStatus.Rejected, 0m), (await StatusAsync(id), await UsedDaysAsync(type)));
        Assert.Contains("Busy period", await employee.Client.GetStringAsync($"/LeaveRequests/Details/{id}"));
        Assert.Equal([NotificationKeys.OwnLeaveRejected], await NotificationsAsync(employee, id));
    }

    [DatabaseFact]
    public async Task OtherManagers_AndTheEmployee_CannotSeeOrDecide()
    {
        var home = await database.AddHomeAsync();
        var manager = await AddPersonAsync(Roles.DepartmentManager, home);
        var other = await AddPersonAsync(Roles.DepartmentManager, home);
        var employee = await AddPersonAsync(Roles.Employee, home, manager);
        var id = await SubmitAsync(employee, await AddTypeAsync(employee), Sunday);

        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.GetAsync(Details(id))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(other, id, "Approve", "AAAAAAAAB9E=")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.Client.GetAsync(Details(id))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(employee, id, "Approve", "AAAAAAAAB9E=")).StatusCode);

        // A manager's own request goes to HR, never to the manager.
        var own = await SubmitAsync(manager, await AddTypeAsync(manager), Sunday);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.Client.GetAsync(Details(own))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(manager, own, "Approve", "AAAAAAAAB9E=")).StatusCode);
        Assert.Equal(LeaveRequestStatus.PendingHr, await StatusAsync(own));
    }

    [DatabaseFact]
    public async Task HrOfficer_IsDecidedByTheirManagerAlone_NotByAColleague()
    {
        var home = await database.AddHomeAsync();
        var hrManager = await AddPersonAsync(Roles.HRManager, home);
        var officer = await AddPersonAsync(Roles.HROfficer, home, hrManager);
        var colleague = await AddPersonAsync(Roles.HROfficer, home, hrManager);
        var type = await AddTypeAsync(officer, balance: 5);
        var id = await SubmitAsync(officer, type, Sunday);

        Assert.Equal(HttpStatusCode.NotFound, (await colleague.Client.GetAsync(Details(id))).StatusCode);
        await DecideAsync(hrManager, id, "Approve");

        Assert.Equal((LeaveRequestStatus.Approved, 1m), (await StatusAsync(id), await UsedDaysAsync(type)));
    }

    [DatabaseFact]
    public async Task HrManager_IsDecidedByTheManagerAbove_NeverByTheirTeam()
    {
        var home = await database.AddHomeAsync();
        var director = await AddPersonAsync(Roles.DepartmentManager, home);
        var hrManager = await AddPersonAsync(Roles.HRManager, home, director);
        var officer = await AddPersonAsync(Roles.HROfficer, home, hrManager);
        var id = await SubmitAsync(hrManager, await AddTypeAsync(hrManager), Sunday);

        Assert.Equal(HttpStatusCode.NotFound, (await officer.Client.GetAsync(Details(id))).StatusCode);
        Assert.Empty(await NotificationsAsync(officer, id));
        await DecideAsync(director, id, "Approve");

        Assert.Equal(LeaveRequestStatus.Approved, await StatusAsync(id));
    }

    [DatabaseFact]
    public async Task ManagerWhoCanNoLongerSignIn_IsReplacedByHr()
    {
        var home = await database.AddHomeAsync();
        var manager = await AddPersonAsync(Roles.DepartmentManager, home);
        var employee = await AddPersonAsync(Roles.Employee, home, manager);
        var officer = await AddPersonAsync(Roles.HROfficer, await database.AddHomeAsync());
        var type = await AddTypeAsync(employee);
        var before = await SubmitAsync(employee, type, Sunday);
        await using (var db = database.CreateContext())
        {
            await db.Users.Where(u => u.Id == manager.User.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(u => u.LockoutEnd, ApplicationUser.DisabledUntil));
        }

        var after = await SubmitAsync(employee, type, Sunday.AddDays(1));

        Assert.Equal(LeaveRequestStatus.PendingHr, await StatusAsync(after));
        await DecideAsync(officer, before, "Approve");
        Assert.Equal(LeaveRequestStatus.Approved, await StatusAsync(before));
    }

    [DatabaseFact]
    public async Task FinalApproval_ChecksTheBalanceAgain()
    {
        var employee = await AddPersonAsync(Roles.Employee, await database.AddHomeAsync());
        var officer = await AddPersonAsync(Roles.HROfficer, await database.AddHomeAsync());
        var type = await AddTypeAsync(employee, balance: 1);
        var id = await SubmitAsync(employee, type, Sunday);
        await using (var db = database.CreateContext())
        {
            (await db.LeaveBalances.SingleAsync(b => b.LeaveTypeId == type)).Deduct(1);
            await db.SaveChangesAsync();
        }

        var html = await HtmlAsync(await DecideAsync(officer, id, "Approve", "Kept text"));

        Assert.Contains(UserMessages.LeaveApprovalBalanceNotEnough, html);
        Assert.Contains("Kept text", html);
        Assert.Equal((LeaveRequestStatus.PendingHr, 1m), (await StatusAsync(id), await UsedDaysAsync(type)));
    }

    [DatabaseFact]
    public async Task FinalApproval_OfTwoColleaguesAtTheSameMoment_KeepsTheDepartmentLimit()
    {
        // Two people and 20% make one person on the same day.
        var home = await database.AddHomeAsync();
        var first = await AddPersonAsync(Roles.Employee, home);
        var second = await AddPersonAsync(Roles.Employee, home);
        var hr = await database.AddHomeAsync();
        var officers = new[] { await AddPersonAsync(Roles.HROfficer, hr), await AddPersonAsync(Roles.HROfficer, hr) };
        var type = await AddTypeAsync(first, countsTowardLimit: true);
        var ids = new[] { await SubmitAsync(first, type, Sunday), await SubmitAsync(second, type, Sunday) };
        Assert.Contains("0 already on leave, 1 allowed", await officers[0].Client.GetStringAsync(Details(ids[0])));

        var answers = await Task.WhenAll(DecideAsync(officers[0], ids[0], "Approve"), DecideAsync(officers[1], ids[1], "Approve"));

        var refused = Assert.Single(answers, a => a.StatusCode == HttpStatusCode.OK);
        Assert.Contains(UserMessages.LeaveApprovalDepartmentLimit, await HtmlAsync(refused));
        Assert.Equal(
            [LeaveRequestStatus.PendingHr, LeaveRequestStatus.Approved],
            new[] { await StatusAsync(ids[0]), await StatusAsync(ids[1]) }.Order());
    }

    [DatabaseFact]
    public async Task HolidayAddedLater_IsNotDeducted()
    {
        var employee = await AddPersonAsync(Roles.Employee, await database.AddHomeAsync());
        var officer = await AddPersonAsync(Roles.HROfficer, await database.AddHomeAsync());
        var type = await AddTypeAsync(employee, balance: 5);
        var tuesday = Sunday.AddDays(2);
        int id;
        await using (var db = database.CreateContext())
        {
            var request = LeaveRequest.Submit(employee.EmployeeId, type, Sunday.AddDays(1), tuesday, 2, null, DateTime.UtcNow, false);
            db.LeaveRequests.Add(request);
            db.PublicHolidays.Add(PublicHoliday.Create(tuesday, "Added later"));
            await db.SaveChangesAsync();
            id = request.Id;
        }

        try
        {
            await DecideAsync(officer, id, "Approve");
            Assert.Equal((LeaveRequestStatus.Approved, 1m), (await StatusAsync(id), await UsedDaysAsync(type)));
        }
        finally
        {
            await using var db = database.CreateContext();
            await db.PublicHolidays.Where(h => h.Date == tuesday).ExecuteDeleteAsync();
        }
    }

    [DatabaseFact]
    public async Task RequestEditedAfterThePageWasOpened_IsNotApprovedUnseen()
    {
        var employee = await AddPersonAsync(Roles.Employee, await database.AddHomeAsync());
        var officer = await AddPersonAsync(Roles.HROfficer, await database.AddHomeAsync());
        var id = await SubmitAsync(employee, await AddTypeAsync(employee), Sunday);
        var opened = VersionIn(await officer.Client.GetStringAsync(Details(id)));
        await using (var db = database.CreateContext())
        {
            var request = await db.LeaveRequests.Include(r => r.Approvals).SingleAsync(r => r.Id == id);
            request.Update(request.LeaveTypeId, Sunday, Sunday.AddDays(3), 4, null);
            await db.SaveChangesAsync();
        }

        var html = await HtmlAsync(await PostAsync(officer, id, "Approve", opened));

        Assert.Contains(UserMessages.RecordChangedByAnotherUser, html);
        Assert.Contains($"href=\"{Details(id)}\"", html); // The way to the latest information.
        Assert.Equal(LeaveRequestStatus.PendingHr, await StatusAsync(id));
    }

    [DatabaseFact]
    public async Task Notifications_OpenTheRightPage()
    {
        var employee = await AddPersonAsync(Roles.Employee, await database.AddHomeAsync());
        var officer = await AddPersonAsync(Roles.HROfficer, await database.AddHomeAsync());
        var id = await SubmitAsync(employee, await AddTypeAsync(employee), Sunday);

        Assert.Equal(Details(id), await OpenNotificationAsync(officer, id));
        await DecideAsync(officer, id, "Approve");
        Assert.Equal($"/LeaveRequests/Details/{id}", await OpenNotificationAsync(employee, id));
    }

    private async Task<Person> AddPersonAsync(string role, TestHome home, Person? manager = null)
    {
        var (client, user) = await AddSignedInUserAsync(role);
        return new Person(client, user, await database.AddEmployeeAsync(home, manager?.EmployeeId, user.Id));
    }

    /// <param name="balance">Null for a type without a balance.</param>
    private async Task<int> AddTypeAsync(Person person, decimal? balance = null, bool countsTowardLimit = false)
    {
        await using var db = database.CreateContext();
        var type = LeaveType.Create(
            $"Type {TestData.UniqueCode()}", null, true, balance is not null, balance is null ? 0 : 14, countsTowardLimit);
        db.LeaveTypes.Add(type);
        await db.SaveChangesAsync();
        if (balance is not null)
        {
            db.LeaveBalances.Add(LeaveBalance.Create(person.EmployeeId, type.Id, Sunday.Year, balance.Value));
            await db.SaveChangesAsync();
        }

        return type.Id;
    }

    private async Task<int> SubmitAsync(Person person, int typeId, DateOnly day)
    {
        var response = await PostFormAsync(person.Client, "/", "/Home/RequestLeave", new()
        {
            ["LeaveTypeId"] = $"{typeId}",
            ["StartDate"] = $"{day:yyyy-MM-dd}",
            ["EndDate"] = $"{day:yyyy-MM-dd}",
        });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        await using var db = database.CreateContext();
        return await db.LeaveRequests
            .Where(r => r.EmployeeId == person.EmployeeId).OrderByDescending(r => r.Id).Select(r => r.Id).FirstAsync();
    }

    /// <summary>Like the browser: opens the page and answers. When the page has no form any more, an old version is sent.</summary>
    private static async Task<HttpResponseMessage> DecideAsync(Person person, int id, string action, string? comment = null)
    {
        var page = await person.Client.GetStringAsync(Details(id));
        return await PostAsync(person, id, action, page.Contains("name=\"RowVersion\"") ? VersionIn(page) : "AAAAAAAAB9E=", comment);
    }

    private static Task<HttpResponseMessage> PostAsync(Person person, int id, string action, string version, string? comment = null) =>
        PostFormAsync(person.Client, "/", $"/LeaveApprovals/{action}/{id}", new()
        {
            ["RowVersion"] = version,
            ["Comment"] = comment ?? string.Empty,
        });

    private async Task<string?> OpenNotificationAsync(Person person, int requestId)
    {
        await using var db = database.CreateContext();
        var id = await db.Notifications
            .Where(n => n.RecipientUserId == person.User.Id && n.RelatedId == requestId && n.RelatedEntity == nameof(LeaveRequest))
            .Select(n => n.Id).SingleAsync();
        return (await PostFormAsync(person.Client, "/", $"/Notifications/Open/{id}", [])).Headers.Location?.OriginalString;
    }

    private async Task<List<string>> NotificationsAsync(Person person, int requestId)
    {
        await using var db = database.CreateContext();
        return await db.Notifications
            .Where(n => n.RecipientUserId == person.User.Id && n.RelatedId == requestId && n.RelatedEntity == nameof(LeaveRequest))
            .Select(n => n.MessageKey).ToListAsync();
    }

    private async Task<LeaveRequestStatus> StatusAsync(int id)
    {
        await using var db = database.CreateContext();
        return await db.LeaveRequests.Where(r => r.Id == id).Select(r => r.Status).SingleAsync();
    }

    private async Task<decimal> UsedDaysAsync(int typeId)
    {
        await using var db = database.CreateContext();
        return await db.LeaveBalances.Where(b => b.LeaveTypeId == typeId).Select(b => b.UsedDays).SingleAsync();
    }

    private static string Details(int id) => $"/LeaveApprovals/Details/{id}";

    private static string VersionIn(string html) =>
        WebUtility.HtmlDecode(html.Split("name=\"RowVersion\" value=\"")[1].Split('"')[0]);

    private sealed record Person(HttpClient Client, ApplicationUser User, int EmployeeId);
}
