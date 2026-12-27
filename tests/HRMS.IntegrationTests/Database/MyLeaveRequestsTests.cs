using HRMS.Application.Common;
using HRMS.Application.LeaveManagement;
using HRMS.Domain.Attendance;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Attendance;
using HRMS.Infrastructure.Employees;
using HRMS.Infrastructure.LeaveManagement;
using HRMS.Infrastructure.Notifications;
using HRMS.Infrastructure.Persistence;
using HRMS.Infrastructure.UserAccounts;
using HRMS.Web.Models;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Database;

/// <summary>The rules of a leave request. In these tests today is Sunday 11 January 2026; Friday and Saturday are the weekend.</summary>
[Collection(DatabaseCollection.Name)]
public class MyLeaveRequestsTests(TestDatabase database)
{
    private static readonly DateOnly Sunday = new(2026, 1, 11);
    private static readonly DateOnly Thursday = Sunday.AddDays(4);
    private static readonly DateOnly NextSunday = Sunday.AddDays(7);

    private readonly string _userId = Guid.NewGuid().ToString();

    [DatabaseFact]
    public async Task Submit_CountsOnlyWorkingDays_AndHoldsTheBalance()
    {
        await AddMeAsync(await database.AddHomeAsync());
        var type = await AddTypeAsync();
        await AddBalanceAsync(type, 14);

        Assert.Equal(6, await SubmitAsync(type, Sunday, NextSunday)); // Without Friday and Saturday.

        var request = await SingleAsync();
        Assert.Equal((LeaveRequestStatus.PendingHr, 6), (request.Status, request.WorkingDays)); // There is no manager.
        var choice = await ChoiceAsync(type);
        var thisYear = choice.Years[1];
        Assert.Equal((8m, 6), (thisYear.AvailableDays, thisYear.PendingDays));
        Assert.Equal($"8 days available in {thisYear.Year}, after 6 in pending requests.", choice.ToBalanceText(thisYear.Year));
        Assert.Equal($"Your balance for {thisYear.Year + 1} is not available yet.", choice.ToBalanceText(thisYear.Year + 1));
    }

    [DatabaseFact]
    public async Task PublicHoliday_IsNotCounted()
    {
        await AddMeAsync(await database.AddHomeAsync());
        var holiday = new DateOnly(2026, 2, 17); // A Tuesday that no other test uses.
        await using (var db = database.CreateContext())
        {
            db.PublicHolidays.Add(PublicHoliday.Create(holiday, "Test holiday"));
            await db.SaveChangesAsync();
        }

        var type = await AddTypeAsync(usesBalance: false);

        Assert.Equal(2, await SubmitAsync(type, holiday.AddDays(-1), holiday.AddDays(1)));
        await AssertRefusedAsync(UserMessages.LeaveWithoutWorkingDays, "StartDate", type, holiday, holiday);
    }

    [DatabaseFact]
    public async Task Dates_AreChecked()
    {
        await AddMeAsync(await database.AddHomeAsync());
        var type = await AddTypeAsync(usesBalance: false);
        var sick = await AddTypeAsync(usesBalance: false, maxPastDays: 7);

        await AssertRefusedAsync(UserMessages.LeaveEndBeforeStart, "EndDate", type, Thursday, Sunday);
        await AssertRefusedAsync(UserMessages.LeaveAcrossYears, "EndDate", type, new(2026, 12, 30), new(2027, 1, 3));
        await AssertRefusedAsync(UserMessages.LeaveStartTooEarly, "StartDate", type, Sunday.AddDays(-3), Sunday);
        await AssertRefusedAsync(UserMessages.LeaveStartTooEarly, "StartDate", sick, Sunday.AddDays(-8), Sunday);
        await AssertRefusedAsync(UserMessages.LeaveTooFarAhead, "EndDate", type, new(2027, 1, 12), new(2027, 1, 12));
        await AssertRefusedAsync(UserMessages.LeaveWithoutWorkingDays, "StartDate", type, Sunday.AddDays(5), Sunday.AddDays(6));

        Assert.Equal(5, await SubmitAsync(sick, Sunday.AddDays(-7), Sunday.AddDays(-1)));
    }

    [DatabaseFact]
    public async Task Balance_CountsPendingRequests()
    {
        await AddMeAsync(await database.AddHomeAsync());
        var type = await AddTypeAsync();
        await AssertRefusedAsync(UserMessages.LeaveBalanceMissing, "LeaveTypeId", type, Sunday, Sunday);
        await AddBalanceAsync(type, 5);
        await SubmitAsync(type, Sunday, Sunday.AddDays(2)); // 3 days.

        await AssertRefusedAsync(UserMessages.LeaveBalanceNotEnough, "EndDate", type, NextSunday, NextSunday.AddDays(2));
        Assert.Equal(2, await SubmitAsync(type, NextSunday, NextSunday.AddDays(1)));
    }

    [DatabaseFact]
    public async Task Overlap_IsRefused_UntilTheOtherRequestIsCancelled()
    {
        await AddMeAsync(await database.AddHomeAsync());
        var type = await AddTypeAsync(usesBalance: false);
        await SubmitAsync(type, Sunday, Thursday);

        await AssertRefusedAsync(UserMessages.LeaveOverlap, "StartDate", type, Thursday, NextSunday);

        var request = await SingleAsync();
        Assert.True(await RunAsync(async r => await r.CancelAsync(request.Id, (await r.FindAsync(request.Id))!.RowVersion)));
        Assert.Equal(2, await SubmitAsync(type, Thursday, NextSunday));
    }

    [DatabaseFact]
    public async Task DepartmentLimit_CountsApprovedLeaveOfTheLimitedTypesOnly()
    {
        // Six people and 20% make two people on the same day.
        var home = await database.AddHomeAsync();
        await AddMeAsync(home);
        var colleagues = new List<int>();
        for (var i = 0; i < 5; i++)
        {
            colleagues.Add(await database.AddEmployeeAsync(home));
        }

        var limited = await AddTypeAsync(usesBalance: false, countsTowardLimit: true);
        var free = await AddTypeAsync(usesBalance: false);
        var hr = await database.AddEmployeeAsync(await database.AddHomeAsync());

        await AddColleagueLeaveAsync(colleagues[0], limited, Sunday, Sunday.AddDays(1), hr);
        await AddColleagueLeaveAsync(colleagues[1], free, Sunday, Thursday, hr);
        await AddColleagueLeaveAsync(colleagues[2], limited, Sunday, Thursday, approverId: null); // Still pending.
        await AddColleagueLeaveAsync(colleagues[3], limited, Sunday.AddDays(1), Thursday, hr);

        // Two colleagues are away only on Monday.
        await AssertRefusedAsync(UserMessages.DepartmentLeaveLimit, "StartDate", limited, Sunday, Thursday);
        Assert.Equal(1, await SubmitAsync(limited, Sunday, Sunday));
        Assert.Equal(3, await SubmitAsync(limited, Sunday.AddDays(2), Thursday));
        Assert.Equal(1, await SubmitAsync(free, Sunday.AddDays(1), Sunday.AddDays(1)));
    }

    [DatabaseFact]
    public async Task Edit_ChecksTheRulesAgain_WithoutCountingItself()
    {
        await AddMeAsync(await database.AddHomeAsync());
        var type = await AddTypeAsync();
        await AddBalanceAsync(type, 5);
        await SubmitAsync(type, Sunday, Sunday.AddDays(2));
        var id = (await SingleAsync()).Id;

        Assert.True(await UpdateAsync(id, new(type, Sunday, Thursday, "Longer")));
        var error = await Assert.ThrowsAsync<DomainException>(() => UpdateAsync(id, new(type, Sunday, NextSunday, null)));

        Assert.Equal(UserMessages.LeaveBalanceNotEnough, error.Message);
        var request = await SingleAsync();
        Assert.Equal((5, "Longer"), (request.WorkingDays, request.Reason));
    }

    [DatabaseFact]
    public async Task Edit_KeepsAnInactiveTypeAndAnAcceptedFirstDay()
    {
        await AddMeAsync(await database.AddHomeAsync());
        var type = await AddTypeAsync(usesBalance: false);
        await SubmitAsync(type, Sunday, Sunday);
        var id = (await SingleAsync()).Id;
        await using (var db = database.CreateContext())
        {
            (await db.LeaveTypes.SingleAsync(t => t.Id == type)).Deactivate();
            await db.SaveChangesAsync();
        }

        Assert.DoesNotContain(await RunAsync(r => r.ListChoicesAsync()), c => c.LeaveTypeId == type);
        Assert.Contains(await RunAsync(r => r.ListChoicesAsync(id)), c => c.LeaveTypeId == type);
        Assert.True(await RunAsync(
            async r => await r.UpdateAsync(id, new(type, Sunday, Thursday, null), (await r.FindAsync(id))!.RowVersion),
            today: Sunday.AddDays(1)));
        await AssertRefusedAsync(UserMessages.LeaveTypeNotAvailable, "LeaveTypeId", type, NextSunday, NextSunday);
    }

    [DatabaseFact]
    public async Task AnsweredRequest_CannotBeEditedOrCancelled()
    {
        var home = await database.AddHomeAsync();
        var manager = await database.AddEmployeeAsync(home);
        await AddMeAsync(home, manager);
        var type = await AddTypeAsync(usesBalance: false);
        await SubmitAsync(type, Sunday, Sunday);
        var id = (await SingleAsync()).Id;
        var openedBefore = (await RunAsync(r => r.FindAsync(id)))!;
        await using (var db = database.CreateContext())
        {
            (await db.LeaveRequests.Include(r => r.Approvals).SingleAsync(r => r.Id == id)).ApproveByHr(manager, null, DateTime.UtcNow);
            await db.SaveChangesAsync();
        }

        Assert.True(openedBefore.CanChange);
        Assert.False((await RunAsync(r => r.FindAsync(id)))!.CanChange);
        await Assert.ThrowsAsync<DomainException>(() => RunAsync(r => r.CancelAsync(id, openedBefore.RowVersion)));
        await Assert.ThrowsAsync<DomainException>(() => UpdateAsync(id, new(type, Thursday, Thursday, null)));
        Assert.Equal(LeaveRequestStatus.Approved, (await SingleAsync()).Status);
    }

    [DatabaseFact]
    public async Task OldPage_DoesNotOverwriteANewerChange()
    {
        await AddMeAsync(await database.AddHomeAsync());
        var type = await AddTypeAsync(usesBalance: false);
        await SubmitAsync(type, Sunday, Sunday);
        var id = (await SingleAsync()).Id;
        var oldVersion = (await RunAsync(r => r.FindAsync(id)))!.RowVersion;
        await UpdateAsync(id, new(type, Thursday, Thursday, null));

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
            () => RunAsync(r => r.UpdateAsync(id, new(type, Sunday, Thursday, null), oldVersion)));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => RunAsync(r => r.CancelAsync(id, oldVersion)));
    }

    [DatabaseFact]
    public async Task TwoClicksAtTheSameMoment_SubmitOneRequest()
    {
        await AddMeAsync(await database.AddHomeAsync());
        var type = await AddTypeAsync(usesBalance: false);

        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            Record.ExceptionAsync(() => SubmitAsync(type, Sunday, Sunday))));

        Assert.Equal(UserMessages.LeaveOverlap, Assert.Single(results, e => e is not null)!.Message);
        Assert.NotNull(await SingleAsync());
    }

    [DatabaseFact]
    public async Task SuspendedEmployee_CannotSubmit()
    {
        await AddMeAsync(await database.AddHomeAsync(), status: EmploymentStatus.Suspended);

        Assert.Null(await SubmitAsync(await AddTypeAsync(usesBalance: false), Sunday, Sunday));
    }

    /// <returns>The working days of the new request.</returns>
    private async Task<int?> SubmitAsync(int typeId, DateOnly start, DateOnly end) =>
        (await RunAsync(r => r.SubmitAsync(new LeaveRequestInput(typeId, start, end, null))))?.WorkingDays;

    private Task<bool> UpdateAsync(int id, LeaveRequestInput input) =>
        RunAsync(async r => await r.UpdateAsync(id, input, (await r.FindAsync(id))!.RowVersion));

    private async Task<LeaveChoice> ChoiceAsync(int typeId) =>
        (await RunAsync(r => r.ListChoicesAsync())).Single(c => c.LeaveTypeId == typeId);

    private async Task AssertRefusedAsync(string message, string field, int typeId, DateOnly start, DateOnly end)
    {
        var error = await Assert.ThrowsAsync<DomainException>(() => SubmitAsync(typeId, start, end));
        Assert.Equal((message, field), (error.Message, error.Field));
    }

    /// <summary>Every call gets its own context, like a request.</summary>
    private async Task<T> RunAsync<T>(Func<IMyLeaveRequests, Task<T>> action, DateOnly? today = null)
    {
        await using var db = database.CreateContext();
        var clock = new CompanyClock(new FixedTime(today ?? Sunday), TimeZoneInfo.FindSystemTimeZoneById("Asia/Amman"));
        var rules = new LeaveRequestRules(db, new LeaveCalendar(db, new WorkCalendar(db)), clock);
        var approvers = new LeaveApprovers(db, new UserDirectory(db));
        var employees = new EmployeeSummaries(db);
        var notifications = new LeaveNotifications(approvers, employees, new NotificationSender(db, clock));
        return await action(new MyLeaveRequests(db, rules, approvers, notifications, employees, new SignedIn(_userId), clock));
    }

    private async Task AddMeAsync(TestHome home, int? managerId = null, EmploymentStatus status = EmploymentStatus.Active)
    {
        await using (var db = database.CreateContext())
        {
            db.Users.Add(new() { Id = _userId, UserName = _userId, NormalizedUserName = _userId.ToUpperInvariant() });
            await db.SaveChangesAsync();
        }

        await database.AddEmployeeAsync(home, managerId, _userId, status: status);
    }

    private async Task<int> AddTypeAsync(bool usesBalance = true, bool countsTowardLimit = false, int maxPastDays = 0)
    {
        await using var db = database.CreateContext();
        var type = LeaveType.Create(
            $"Type {TestData.UniqueCode()}", null, true, usesBalance, usesBalance ? 14 : 0, countsTowardLimit, maxPastDays);
        db.LeaveTypes.Add(type);
        await db.SaveChangesAsync();
        return type.Id;
    }

    private async Task AddBalanceAsync(int typeId, decimal days)
    {
        await using var db = database.CreateContext();
        db.LeaveBalances.Add(LeaveBalance.Create(await MyIdAsync(db), typeId, 2026, days));
        await db.SaveChangesAsync();
    }

    private async Task AddColleagueLeaveAsync(int employeeId, int typeId, DateOnly start, DateOnly end, int? approverId)
    {
        await using var db = database.CreateContext();
        var request = LeaveRequest.Submit(employeeId, typeId, start, end, 1, null, DateTime.UtcNow, hasDirectManager: false);
        if (approverId is not null)
        {
            request.ApproveByHr(approverId.Value, null, DateTime.UtcNow);
        }

        db.LeaveRequests.Add(request);
        await db.SaveChangesAsync();
    }

    private async Task<LeaveRequest> SingleAsync()
    {
        await using var db = database.CreateContext();
        var id = await MyIdAsync(db);
        return await db.LeaveRequests.SingleAsync(r => r.EmployeeId == id);
    }

    private Task<int> MyIdAsync(HrmsDbContext db) =>
        db.Employees.Where(e => e.IdentityUserId == _userId).Select(e => e.Id).SingleAsync();

    private sealed class FixedTime(DateOnly today) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(today.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero);
    }

    private sealed class SignedIn(string userId) : ICurrentUser
    {
        public string? UserId => userId;

        public bool HasPermission(string permission) => false;
    }
}
