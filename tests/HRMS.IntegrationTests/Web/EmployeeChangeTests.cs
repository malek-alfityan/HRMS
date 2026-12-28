using System.Net;
using System.Text.RegularExpressions;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.Notifications.Contracts;
using HRMS.Domain.Attendance;
using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Employees;
using HRMS.Infrastructure.Identity;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRMS.IntegrationTests.Web;

/// <summary>What happens to leave and attendance when an employee is suspended, leaves, or gets another manager.</summary>
[Collection(DatabaseCollection.Name)]
public partial class EmployeeChangeTests(TestDatabase database) : WebTest
{
    private static readonly DateOnly Monday = new(2026, 6, 8);
    private static readonly DateOnly Tuesday = Monday.AddDays(1);

    [DatabaseFact]
    public async Task EndService_CancelsAndShortensLeave_AndReturnsTheDays()
    {
        var home = await database.AddHomeAsync();
        var employee = await AddPersonAsync(Roles.Employee, home);
        var hr = await AddPersonAsync(Roles.HRManager, await database.AddHomeAsync());
        var type = await AddTypeAsync(employee, balance: 10);
        var before = await AddLeaveAsync(employee, type, Monday.AddDays(-1), days: 1, approver: hr);
        var running = await AddLeaveAsync(employee, type, Monday, days: 4, approver: hr);
        var later = await AddLeaveAsync(employee, type, Monday.AddDays(6), days: 1, approver: hr);
        var pending = await AddLeaveAsync(employee, type, Monday.AddDays(13), days: 1);

        var preview = await HtmlAsync(await hr.Client.GetAsync(
            $"/Employees/EndServiceLeave/{employee.EmployeeId}?lastWorkingDay={Tuesday:yyyy-MM-dd}"));
        Assert.Contains("1 request without an answer will be cancelled.", preview);
        Assert.Contains("1 approved leave after the last working day will be cancelled.", preview);
        Assert.Contains("1 approved leave that ends on 11/06/2026 will end on the last working day.", preview);
        Assert.Contains("3 days return to the leave balance.", preview);
        Assert.Equal(6m, await UsedDaysAsync(type)); // Looking changes nothing.

        await EndServiceAsync(hr, employee, Tuesday);

        Assert.Equal((LeaveRequestStatus.Approved, Monday.AddDays(-1), 1), await LeaveAsync(before));
        Assert.Equal((LeaveRequestStatus.Approved, Tuesday, 2), await LeaveAsync(running));
        Assert.Equal(LeaveRequestStatus.Cancelled, (await LeaveAsync(later)).Status);
        Assert.Equal(LeaveRequestStatus.Cancelled, (await LeaveAsync(pending)).Status);
        Assert.Equal(3m, await UsedDaysAsync(type));
    }

    [DatabaseFact]
    public async Task EndService_WhenRefused_ChangesNoLeave()
    {
        var employee = await AddPersonAsync(Roles.Employee, await database.AddHomeAsync());
        var hr = await AddPersonAsync(Roles.HRManager, await database.AddHomeAsync());
        var pending = await AddLeaveAsync(employee, await AddTypeAsync(employee), Monday, days: 1);
        await CheckInAsync(employee, DateTime.UtcNow.AddMinutes(-1));

        var answer = await SendAsync(hr, "EndService", employee, new() { ["Reason"] = "Dismissal", ["LastWorkingDay"] = "2026-06-09" });

        Assert.Contains(UserMessages.TerminationNoteRequired, await HtmlAsync(answer));
        Assert.Equal(LeaveRequestStatus.PendingHr, (await LeaveAsync(pending)).Status);
        Assert.Equal(AttendanceStatus.Open, (await SessionAsync(employee)).Status);
    }

    [DatabaseTheory]
    [InlineData("Suspend")]
    [InlineData("EndService")]
    public async Task WorkStops_ChecksOutNow(string page)
    {
        var employee = await AddPersonAsync(Roles.Employee, await database.AddHomeAsync());
        var hr = await AddPersonAsync(Roles.HRManager, await database.AddHomeAsync());
        var start = DateTime.UtcNow.AddSeconds(-1);
        await CheckInAsync(employee, start);

        await StopAsync(hr, employee, page);

        var session = await SessionAsync(employee);
        Assert.Equal(AttendanceStatus.Complete, session.Status);
        Assert.InRange(session.CheckOutUtc!.Value, start, DateTime.UtcNow);
    }

    [DatabaseFact]
    public async Task WorkStops_WithASessionFromAnEarlierDay_LeavesTheTimeToHr()
    {
        var employee = await AddPersonAsync(Roles.Employee, await database.AddHomeAsync());
        var hr = await AddPersonAsync(Roles.HRManager, await database.AddHomeAsync());
        await CheckInAsync(employee, DateTime.UtcNow.AddDays(-3));

        await StopAsync(hr, employee, "Suspend");

        var session = await SessionAsync(employee);
        Assert.Equal((AttendanceStatus.MissingCheckOut, (DateTime?)null), (session.Status, session.CheckOutUtc));
    }

    [DatabaseFact]
    public async Task RequestOfASuspendedEmployee_WaitsUntilTheyReturn()
    {
        var home = await database.AddHomeAsync();
        var manager = await AddPersonAsync(Roles.DepartmentManager, home);
        var employee = await AddPersonAsync(Roles.Employee, home, manager);
        var hr = await AddPersonAsync(Roles.HRManager, await database.AddHomeAsync());
        var type = await AddTypeAsync(employee, balance: 10);
        var approved = await AddLeaveAsync(employee, type, Monday, days: 2, approver: hr);
        var pending = await AddLeaveAsync(employee, type, Monday.AddDays(6), days: 1, hasManager: true);

        await StopAsync(hr, employee, "Suspend");

        Assert.Equal(LeaveRequestStatus.PendingManager, (await LeaveAsync(pending)).Status);
        Assert.Equal((LeaveRequestStatus.Approved, Tuesday, 2), await LeaveAsync(approved));
        var page = await manager.Client.GetStringAsync($"/LeaveApprovals/Details/{pending}");
        Assert.Contains("This employee is suspended.", page);
        Assert.DoesNotContain("name=\"RowVersion\"", page);
        Assert.DoesNotContain($"/LeaveApprovals/Details/{pending}", await manager.Client.GetStringAsync("/LeaveApprovals"));
        var refused = await PostFormAsync(
            manager.Client, "/", $"/LeaveApprovals/Approve/{pending}", new() { ["RowVersion"] = "AAAAAAAAB9E=" });
        Assert.Contains(UserMessages.LeaveNotWaiting, await HtmlAsync(refused));

        await SaveAsync(hr, "Activate", employee, []);

        Assert.Contains("name=\"RowVersion\"", await manager.Client.GetStringAsync($"/LeaveApprovals/Details/{pending}"));
        Assert.Equal([NotificationKeys.LeaveWaiting], await NotificationsAsync(manager, pending));
    }

    [DatabaseFact]
    public async Task ReturnFromSuspension_GivesTheLeaveDaysBack_Once()
    {
        var employee = await AddPersonAsync(Roles.Employee, await database.AddHomeAsync());
        var hr = await AddPersonAsync(Roles.HRManager, await database.AddHomeAsync());
        await using (var db = database.CreateContext())
        {
            await db.Employees.Where(e => e.Id == employee.EmployeeId)
                .ExecuteUpdateAsync(set => set.SetProperty(e => e.EmploymentStatus, EmploymentStatus.Probation));
        }

        var type = await AddTypeAsync(employee, balance: 10);
        var before = await AddLeaveAsync(employee, type, Monday.AddDays(-1), days: 1, approver: hr);
        var during = await AddLeaveAsync(employee, type, Monday, days: 4, approver: hr);
        var pending = await AddLeaveAsync(employee, type, Monday.AddDays(6), days: 2);
        await SuspendAsync(hr, employee, from: Tuesday, lastDay: Monday.AddDays(6)); // Until the next Sunday.
        Assert.Equal(5m, await UsedDaysAsync(type));

        using (var scope = Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<SuspensionEnds>().ReturnAllAsync(CancellationToken.None);
        }

        Assert.Equal((LeaveRequestStatus.Approved, Monday.AddDays(3), 1), await LeaveAsync(during));
        Assert.Equal(1, (await LeaveAsync(before)).WorkingDays);
        Assert.Equal(2m, await UsedDaysAsync(type));
        Assert.Equal([NotificationKeys.OwnLeaveSuspended], await NotificationsAsync(employee, during));
        Assert.Empty(await NotificationsAsync(employee, before));
        Assert.Contains("You were suspended during your leave for 08/06/2026 to 11/06/2026.", await HtmlAsync(await employee.Client.GetAsync("/Notifications")));

        await SaveAsync(hr, "Activate", employee, []); // The end of the probation returns nothing again.
        Assert.Equal(2m, await UsedDaysAsync(type));

        // A request that waited during the suspension costs only the day after it.
        var url = $"/LeaveApprovals/Details/{pending}";
        var version = RowVersionPattern().Match(await HtmlAsync(await hr.Client.GetAsync(url))).Groups[1].Value;
        await PostFormAsync(hr.Client, url, $"/LeaveApprovals/Approve/{pending}", new() { ["RowVersion"] = version });
        Assert.Equal((LeaveRequestStatus.Approved, Monday.AddDays(7), 1), await LeaveAsync(pending));
        Assert.Equal(3m, await UsedDaysAsync(type));
    }

    [DatabaseTheory]
    [InlineData(2, 2)] // The leave is shortened to the last working day.
    [InlineData(10, 3)] // The leave was already over.
    public async Task EndServiceOfASuspendedEmployee_GivesTheLeaveDaysBack(int lastWorkingDay, int leaveEnds)
    {
        var employee = await AddPersonAsync(Roles.Employee, await database.AddHomeAsync());
        var hr = await AddPersonAsync(Roles.HRManager, await database.AddHomeAsync());
        var type = await AddTypeAsync(employee, balance: 10);
        var leave = await AddLeaveAsync(employee, type, Monday, days: 4, approver: hr);
        await SuspendAsync(hr, employee, from: Tuesday);
        var last = Monday.AddDays(lastWorkingDay);

        var preview = await HtmlAsync(await hr.Client.GetAsync(
            $"/Employees/EndServiceLeave/{employee.EmployeeId}?lastWorkingDay={last:yyyy-MM-dd}"));
        Assert.Contains("3 days return to the leave balance.", preview);
        await EndServiceAsync(hr, employee, last);

        Assert.Equal((LeaveRequestStatus.Approved, Monday.AddDays(leaveEnds), 1), await LeaveAsync(leave));
        Assert.Equal(1m, await UsedDaysAsync(type));
    }

    [DatabaseFact]
    public async Task SuspendedManager_IsReplacedByHr_WhoIsToldOnce()
    {
        var home = await database.AddHomeAsync();
        var manager = await AddPersonAsync(Roles.DepartmentManager, home);
        var employee = await AddPersonAsync(Roles.Employee, home, manager);
        var hr = await AddPersonAsync(Roles.HRManager, await database.AddHomeAsync());
        var type = await AddTypeAsync(employee);
        var forManager = await AddLeaveAsync(employee, type, Monday, days: 1, hasManager: true);
        var forHr = await AddLeaveAsync(employee, type, Monday.AddDays(6), days: 1);

        await StopAsync(hr, manager, "Suspend");

        Assert.Equal([NotificationKeys.LeaveWaiting], await NotificationsAsync(hr, forManager));
        Assert.Empty(await NotificationsAsync(hr, forHr)); // It was already waiting for HR.
        Assert.Contains("name=\"RowVersion\"", await hr.Client.GetStringAsync($"/LeaveApprovals/Details/{forManager}"));
    }

    [DatabaseFact]
    public async Task EndServiceOfAManager_CancelsTheirOwnRequests_AndTellsTheNewManagerAboutTheTeam()
    {
        var home = await database.AddHomeAsync();
        var manager = await AddPersonAsync(Roles.DepartmentManager, home);
        var successor = await AddPersonAsync(Roles.DepartmentManager, home);
        var employee = await AddPersonAsync(Roles.Employee, home, manager);
        var hr = await AddPersonAsync(Roles.HRManager, await database.AddHomeAsync());
        var type = await AddTypeAsync(employee);
        var own = await AddLeaveAsync(manager, type, Monday, days: 1);
        var ofTeam = await AddLeaveAsync(employee, type, Monday, days: 1, hasManager: true);

        await EndServiceAsync(hr, manager, Tuesday, successor);

        Assert.Equal(LeaveRequestStatus.Cancelled, (await LeaveAsync(own)).Status);
        Assert.Equal(LeaveRequestStatus.PendingManager, (await LeaveAsync(ofTeam)).Status);
        Assert.Equal([NotificationKeys.LeaveWaiting], await NotificationsAsync(successor, ofTeam));
        Assert.Empty(await NotificationsAsync(hr, ofTeam));
        Assert.Contains("name=\"RowVersion\"", await successor.Client.GetStringAsync($"/LeaveApprovals/Details/{ofTeam}"));
    }

    [DatabaseFact]
    public async Task Preview_NeedsADate_AndThePermission()
    {
        var hr = await AddPersonAsync(Roles.HROfficer, await database.AddHomeAsync());
        var url = $"/Employees/EndServiceLeave/{hr.EmployeeId}";

        Assert.Equal(HttpStatusCode.BadRequest, (await hr.Client.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await hr.Client.GetAsync($"{url}?lastWorkingDay=x")).StatusCode);
        Assert.Contains("No leave requests are affected.", await hr.Client.GetStringAsync($"{url}?lastWorkingDay=2026-06-09"));
        var manager = await SignedInAsync(Roles.DepartmentManager);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync($"{url}?lastWorkingDay=2026-06-09")).StatusCode);
    }

    private async Task<Person> AddPersonAsync(string role, TestHome home, Person? manager = null)
    {
        var (client, user) = await AddSignedInUserAsync(role);
        return new Person(client, user, await database.AddEmployeeAsync(home, manager?.EmployeeId, user.Id));
    }

    private async Task<int> AddTypeAsync(Person person, decimal? balance = null)
    {
        await using var db = database.CreateContext();
        var type = LeaveType.Create($"Type {TestData.UniqueCode()}", null, true, balance is not null, balance is null ? 0 : 14, false);
        db.LeaveTypes.Add(type);
        await db.SaveChangesAsync();
        if (balance is not null)
        {
            db.LeaveBalances.Add(LeaveBalance.Create(person.EmployeeId, type.Id, Monday.Year, balance.Value));
            await db.SaveChangesAsync();
        }

        return type.Id;
    }

    /// <param name="approver">When given, the leave is approved and its days are deducted.</param>
    private async Task<int> AddLeaveAsync(
        Person person, int typeId, DateOnly start, int days, Person? approver = null, bool hasManager = false)
    {
        await using var db = database.CreateContext();
        var request = LeaveRequest.Submit(
            person.EmployeeId, typeId, start, start.AddDays(days - 1), days, null, DateTime.UtcNow, hasManager);
        if (approver is not null)
        {
            request.ApproveByHr(approver.EmployeeId, null, DateTime.UtcNow);
            (await db.LeaveBalances.SingleAsync(b => b.LeaveTypeId == typeId)).Deduct(days);
        }

        db.LeaveRequests.Add(request);
        await db.SaveChangesAsync();
        return request.Id;
    }

    private async Task CheckInAsync(Person person, DateTime utc)
    {
        // The day as the company clock shows it, like a real check-in.
        var day = DateOnly.FromDateTime(Services.GetRequiredService<CompanyClock>().ToCompanyTime(utc));
        await using var db = database.CreateContext();
        db.AttendanceSessions.Add(AttendanceSession.CheckIn(person.EmployeeId, day, utc, false, false));
        await db.SaveChangesAsync();
    }

    private async Task<AttendanceSession> SessionAsync(Person person)
    {
        await using var db = database.CreateContext();
        return await db.AttendanceSessions.SingleAsync(s => s.EmployeeId == person.EmployeeId);
    }

    private async Task<(LeaveRequestStatus Status, DateOnly EndDate, int WorkingDays)> LeaveAsync(int id)
    {
        await using var db = database.CreateContext();
        var request = await db.LeaveRequests.SingleAsync(r => r.Id == id);
        return (request.Status, request.EndDate, request.WorkingDays);
    }

    private async Task<decimal> UsedDaysAsync(int typeId)
    {
        await using var db = database.CreateContext();
        return await db.LeaveBalances.Where(b => b.LeaveTypeId == typeId).Select(b => b.UsedDays).SingleAsync();
    }

    private async Task<List<string>> NotificationsAsync(Person person, int requestId)
    {
        await using var db = database.CreateContext();
        return await db.Notifications
            .Where(n => n.RecipientUserId == person.User.Id && n.RelatedId == requestId && n.RelatedEntity == nameof(LeaveRequest))
            .Select(n => n.MessageKey).ToListAsync();
    }

    /// <summary>Suspends today and then moves the suspension to the past.</summary>
    private async Task SuspendAsync(Person hr, Person employee, DateOnly from, DateOnly? lastDay = null)
    {
        await StopAsync(hr, employee, "Suspend");
        await using var db = database.CreateContext();
        await db.Suspensions.Where(s => s.EmployeeId == employee.EmployeeId).ExecuteUpdateAsync(set => set
            .SetProperty(s => s.StartDate, from)
            .SetProperty(s => s.PlannedLastDay, lastDay));
    }

    private static Task StopAsync(Person hr, Person employee, string page) =>
        page == "Suspend"
            ? SaveAsync(hr, page, employee, new() { ["Reason"] = "Internal review" })
            : EndServiceAsync(hr, employee, Tuesday);

    private static Task EndServiceAsync(Person hr, Person employee, DateOnly lastWorkingDay, Person? newManager = null) =>
        SaveAsync(hr, "EndService", employee, new()
        {
            ["Reason"] = nameof(TerminationReason.Resignation),
            ["LastWorkingDay"] = $"{lastWorkingDay:yyyy-MM-dd}",
            ["Note"] = "Moved abroad",
            ["ReportsManagerEmployeeId"] = $"{newManager?.EmployeeId}",
        });

    private static async Task SaveAsync(Person hr, string page, Person employee, Dictionary<string, string> fields) =>
        Assert.Equal(HttpStatusCode.Redirect, (await SendAsync(hr, page, employee, fields)).StatusCode);

    private static async Task<HttpResponseMessage> SendAsync(
        Person hr, string page, Person employee, Dictionary<string, string> fields)
    {
        var url = $"/Employees/{page}/{employee.EmployeeId}";
        fields["RowVersion"] = RowVersionPattern().Match(await HtmlAsync(await hr.Client.GetAsync(url))).Groups[1].Value;
        return await PostFormAsync(hr.Client, url, url, fields);
    }

    [GeneratedRegex("name=\"RowVersion\" value=\"([^\"]+)\"")]
    private static partial Regex RowVersionPattern();

    private sealed record Person(HttpClient Client, ApplicationUser User, int EmployeeId);
}
