using System.Net;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.Notifications;
using HRMS.Application.Notifications.Contracts;
using HRMS.Domain.Attendance;
using HRMS.Domain.Notifications;
using HRMS.Infrastructure.Attendance;
using HRMS.Infrastructure.Identity;
using HRMS.IntegrationTests.Database;
using HRMS.Web.Models;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRMS.IntegrationTests.Web;

/// <summary>The search for forgotten check-outs, and the notifications it sends, up to the page of each person.</summary>
[Collection(DatabaseCollection.Name)]
public class NotificationTests(TestDatabase database) : WebTest
{
    private const string Url = "/Notifications";

    [DatabaseFact]
    public async Task ForgottenCheckOut_NotifiesTheEmployeeTheManagerAndHr_Once()
    {
        var (employeeClient, employee) = await AddSignedInUserAsync(Roles.Employee);
        var (managerClient, manager) = await AddSignedInUserAsync(Roles.DepartmentManager);
        var officer = await AddUserAsync(Roles.HROfficer);
        var otherManager = await AddUserAsync(Roles.DepartmentManager);
        var disabledOfficer = await AddUserAsync(Roles.HROfficer);
        var home = await database.AddHomeAsync();
        var managerId = await database.AddEmployeeAsync(home, userId: manager.Id);
        var employeeId = await database.AddEmployeeAsync(home, managerId, employee.Id, firstName: "Dana");
        var yesterday = DateTime.UtcNow.AddDays(-1);
        var workDate = DateOnly.FromDateTime(yesterday);
        await using var db = database.CreateContext();
        await db.Users.Where(u => u.Id == disabledOfficer.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(u => u.LockoutEnd, ApplicationUser.DisabledUntil));
        var forgotten = AttendanceSession.CheckIn(employeeId, workDate, yesterday, false, false);
        db.AttendanceSessions.Add(forgotten);
        db.AttendanceSessions.Add(AttendanceSession.CheckIn(managerId, workDate.AddDays(3), DateTime.UtcNow, false, false)); // Not over yet.
        await db.SaveChangesAsync();

        await ScanAsync();
        await ScanAsync();

        db.ChangeTracker.Clear();
        Assert.Equal(AttendanceStatus.MissingCheckOut, (await db.AttendanceSessions.SingleAsync(s => s.EmployeeId == employeeId)).Status);
        Assert.Equal(AttendanceStatus.Open, (await db.AttendanceSessions.SingleAsync(s => s.EmployeeId == managerId)).Status);
        var sent = await db.Notifications
            .Where(n => n.RelatedId == forgotten.Id // The search also finds the sessions that other tests left open.
                && new[] { employee.Id, manager.Id, officer.Id, otherManager.Id, disabledOfficer.Id }.Contains(n.RecipientUserId))
            .ToDictionaryAsync(n => n.RecipientUserId, n => n.MessageKey);
        Assert.Equal(3, sent.Count);
        Assert.Equal(NotificationKeys.OwnMissingCheckOut, sent[employee.Id]);
        Assert.Equal(NotificationKeys.MissingCheckOut, sent[manager.Id]);
        Assert.Equal(NotificationKeys.MissingCheckOut, sent[officer.Id]);

        var day = workDate.ToShortText();
        Assert.Contains($"You did not check out on {day}.", await PageAsync(employeeClient));
        Assert.Contains($"Dana User did not check out on {day}.", await PageAsync(managerClient));

        // The entry of the audit log says that the system did it, not a person.
        var log = await db.AuditLogs.SingleAsync(l => l.Action == "AttendanceSession.Updated" && l.EntityId == forgotten.Id.ToString());
        Assert.Null(log.ActorUserId);
    }

    [DatabaseFact]
    public async Task Reader_MarksOneThenAllAsRead()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.Auditor);
        Assert.Contains("You have no notifications.", await PageAsync(client));
        await AddAsync(user, 3);
        Assert.Contains("3<span class=\"visually-hidden\"> unread</span>", await HtmlAsync(await client.GetAsync("/")));
        int first;
        await using (var db = database.CreateContext())
        {
            first = await db.Notifications.Where(n => n.RecipientUserId == user.Id).MinAsync(n => n.Id);
        }

        var one = await PostFormAsync(client, Url, $"{Url}/MarkAsRead/{first}", []);

        Assert.Equal(Url, one.Headers.Location?.OriginalString);
        Assert.Contains("2<span class=\"visually-hidden\"> unread</span>", await PageAsync(client));

        await PostFormAsync(client, Url, $"{Url}/MarkAllAsRead", []);

        var after = await PageAsync(client);
        Assert.Contains(UserMessages.NotificationsRead, after);
        Assert.DoesNotContain("unread-count", after);
        await using var check = database.CreateContext();
        Assert.Equal(3, await check.Notifications.CountAsync(n => n.RecipientUserId == user.Id && n.IsRead && n.ReadAtUtc != null));
    }

    [DatabaseFact]
    public async Task SomeoneElsesNotification_CannotBeSeenOrMarked()
    {
        var owner = await AddUserAsync(Roles.Employee);
        await AddAsync(owner, 1);
        var stranger = await SignedInAsync(Roles.HRManager);
        await using var db = database.CreateContext();
        var id = await db.Notifications.Where(n => n.RecipientUserId == owner.Id).Select(n => n.Id).SingleAsync();

        Assert.Contains("You have no notifications.", await PageAsync(stranger));
        var response = await PostFormAsync(stranger, "/Account/ChangePassword", $"{Url}/MarkAsRead/{id}", []);
        await PostFormAsync(stranger, "/Account/ChangePassword", $"{Url}/MarkAllAsRead", []);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.False(await db.Notifications.Where(n => n.Id == id).Select(n => n.IsRead).SingleAsync());
    }

    [DatabaseFact]
    public async Task Bell_ShowsTheLatestOnEveryPage()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.Employee);
        await AddAsync(user, IMyNotifications.LatestCount + 1);

        var home = await HtmlAsync(await client.GetAsync("/"));

        Assert.Contains("class=\"bell-button\"", home);
        Assert.Contains("did not check out on 6 Nov 2026.", home);
        Assert.DoesNotContain("did not check out on 1 Nov 2026.", home); // The sixth is only on the page.
        Assert.DoesNotContain("bell-button", await HtmlAsync(await client.GetAsync("/no-such-page")));
    }

    [DatabaseFact]
    public async Task LongList_HasPages()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.Employee);
        await AddAsync(user, IMyNotifications.PageSize + 1);

        Assert.Contains($"Showing 1 to {IMyNotifications.PageSize} of {IMyNotifications.PageSize + 1} notifications", await PageAsync(client));
        Assert.Contains("Page 2 of 2", await HtmlAsync(await client.GetAsync($"{Url}?page=2")));
    }

    [Fact]
    public void EveryKey_HasItsText()
    {
        var keys = typeof(NotificationKeys).GetFields().Select(field => (string)field.GetRawConstantValue()!).ToList();

        Assert.NotEmpty(keys);
        Assert.All(keys, key => Assert.NotEmpty(NotificationText.For(
            new NotificationItem(1, key, "Sami Nasser", new DateOnly(2026, 12, 24), null, DateTime.UtcNow, false))));
    }

    private async Task ScanAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<MissingCheckOuts>().MarkAllAsync(CancellationToken.None);
    }

    private async Task AddAsync(ApplicationUser user, int count)
    {
        await using var db = database.CreateContext();
        db.Notifications.AddRange(Enumerable.Range(1, count).Select(day => Notification.Create(
            user.Id, NotificationType.MissingCheckOut, NotificationKeys.MissingCheckOut, DateTime.UtcNow, "Sami Nasser", new DateOnly(2026, 11, day))));
        await db.SaveChangesAsync();
    }

    private static async Task<string> PageAsync(HttpClient client) => await HtmlAsync(await client.GetAsync(Url));
}
