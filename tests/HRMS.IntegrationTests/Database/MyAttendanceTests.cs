using HRMS.Application.Attendance;
using HRMS.Application.Common;
using HRMS.Application.Notifications.Contracts;
using HRMS.Domain.Attendance;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Attendance;
using HRMS.Infrastructure.Employees;
using HRMS.Infrastructure.Notifications;
using HRMS.Infrastructure.UserAccounts;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Database;

/// <summary>Check-in and check-out with a clock that the test moves. Times are written as the company clock shows them (UTC+3).</summary>
[Collection(DatabaseCollection.Name)]
public class MyAttendanceTests(TestDatabase database)
{
    private static readonly DateOnly Monday = new(2026, 12, 21);
    private static readonly DateOnly Friday = new(2026, 12, 25);

    private readonly string _userId = Guid.NewGuid().ToString();
    private readonly TestClock _time = new();

    [DatabaseFact]
    public async Task Day_WithTwoSessions_AddsThemUp()
    {
        await AddEmployeeAsync();

        await AtAsync(Monday, "08:02:40", a => a.CheckInAsync());
        await AtAsync(Monday, "12:30:10", a => a.CheckOutAsync());
        await AtAsync(Monday, "13:15:00", a => a.CheckInAsync());
        var before = await AtAsync(Monday, "15:00:00", a => a.FindTodayAsync());
        await AtAsync(Monday, "17:06:59", a => a.CheckOutAsync());
        var after = await AtAsync(Monday, "18:00:00", a => a.FindTodayAsync());

        Assert.True(before!.IsCheckedIn);
        Assert.Equal(new TimeSpan(4, 28, 0), before.Worked);
        Assert.False(after!.IsCheckedIn);
        Assert.Equal(new TimeSpan(8, 19, 0), after.Worked);
        Assert.Equal(DayKind.WorkingDay, after.Kind);
        Assert.Equal("08:02", $"{after.Sessions[0].CheckIn:HH:mm}");
        Assert.All(after.Sessions, s => Assert.Equal((false, false), (s.IsLate, s.IsOutsideWorkHours)));
    }

    [DatabaseTheory]
    [InlineData("08:15:59", false, false)] // Shown as 08:15, which is still inside the limit.
    [InlineData("08:16:00", true, false)]
    [InlineData("07:45:00", false, false)]
    [InlineData("07:44:59", false, true)]
    public async Task FirstCheckIn_IsComparedWithTheWorkHours(string time, bool isLate, bool isOutside)
    {
        await AddEmployeeAsync();

        await AtAsync(Monday, time, a => a.CheckInAsync());

        var session = Assert.Single(await SessionsAsync());
        Assert.Equal((isLate, isOutside), (session.IsLate, session.IsOutsideWorkHours));
    }

    [DatabaseFact]
    public async Task ReturnFromABreak_IsNotLate()
    {
        await AddEmployeeAsync();
        await AtAsync(Monday, "08:00:00", a => a.CheckInAsync());
        await AtAsync(Monday, "12:00:00", a => a.CheckOutAsync());

        await AtAsync(Monday, "13:00:00", a => a.CheckInAsync());

        Assert.All(await SessionsAsync(), s => Assert.False(s.IsLate));
    }

    [DatabaseFact]
    public async Task WeekendAndHoliday_AreOutsideWorkHours_AndNeverLate()
    {
        await AddEmployeeAsync();
        var holiday = new DateOnly(2024, 12, 23); // A Monday that no other test uses.
        await using (var db = database.CreateContext())
        {
            db.PublicHolidays.Add(PublicHoliday.Create(holiday, "Attendance test"));
            await db.SaveChangesAsync();
        }

        await AtAsync(holiday, "10:00:00", a => a.CheckInAsync());
        var onHoliday = await AtAsync(holiday, "11:00:00", a => a.FindTodayAsync());
        await AtAsync(holiday, "12:00:00", a => a.CheckOutAsync());
        await AtAsync(Friday, "10:00:00", a => a.CheckInAsync());
        var onFriday = await AtAsync(Friday, "11:00:00", a => a.FindTodayAsync());

        Assert.Equal((DayKind.PublicHoliday, DayKind.Weekend), (onHoliday!.Kind, onFriday!.Kind));
        Assert.All(await SessionsAsync(), s => Assert.Equal((false, true), (s.IsLate, s.IsOutsideWorkHours)));
    }

    [DatabaseFact]
    public async Task ForgottenCheckOut_IsMarked_AndTheNextDayStartsNormally()
    {
        await AddEmployeeAsync();
        await AtAsync(Monday, "08:00:00", a => a.CheckInAsync());
        var tuesday = Monday.AddDays(1);

        var tooLate = await Assert.ThrowsAsync<DomainException>(() => AtAsync(tuesday, "00:05:00", a => a.CheckOutAsync()));
        Assert.Equal(UserMessages.CheckOutDayPassed, tooLate.Message);
        Assert.Empty((await AtAsync(tuesday, "07:59:00", a => a.FindTodayAsync()))!.Sessions);

        await AtAsync(tuesday, "08:00:00", a => a.CheckInAsync());

        var sessions = await SessionsAsync();
        Assert.Equal([AttendanceStatus.MissingCheckOut, AttendanceStatus.Open], sessions.Select(s => s.Status));
        Assert.Equal([Monday, tuesday], sessions.Select(s => s.WorkDate));
        Assert.Null(sessions[0].CheckOutUtc);

        await using var db = database.CreateContext();
        var notification = await db.Notifications.SingleAsync(n => n.RecipientUserId == _userId);
        Assert.Equal((NotificationKeys.OwnMissingCheckOut, (DateOnly?)Monday), (notification.MessageKey, notification.FirstDay));
    }

    [DatabaseFact]
    public async Task JustAfterMidnight_BelongsToTheNewDay()
    {
        await AddEmployeeAsync();

        await AtAsync(Monday, "00:10:00", a => a.CheckInAsync()); // Still Sunday in UTC.

        Assert.Equal(Monday, Assert.Single(await SessionsAsync()).WorkDate);
    }

    [DatabaseFact]
    public async Task TwoClicksAtTheSameMoment_OpenOneSession()
    {
        await AddEmployeeAsync();

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            Record.ExceptionAsync(() => AtAsync(Monday, "08:00:00", a => a.CheckInAsync()))));

        Assert.Single(results, r => r is null);
        Assert.All(results.OfType<Exception>(), e => Assert.Equal(UserMessages.AlreadyCheckedIn, Assert.IsType<DomainException>(e).Message));
        Assert.Single(await SessionsAsync());
    }

    [DatabaseFact]
    public async Task CheckOut_WithoutCheckIn_IsRefused()
    {
        await AddEmployeeAsync();

        var error = await Assert.ThrowsAsync<DomainException>(() => AtAsync(Monday, "17:00:00", a => a.CheckOutAsync()));

        Assert.Equal(UserMessages.NotCheckedIn, error.Message);
    }

    [DatabaseFact]
    public async Task CheckIn_OnADayOfApprovedLeave_IsAllowedAndNeverLate()
    {
        await AddEmployeeAsync();
        await using (var db = database.CreateContext())
        {
            var employeeId = await db.Employees.Where(e => e.IdentityUserId == _userId).Select(e => e.Id).SingleAsync();
            var approver = await database.AddEmployeeAsync(await database.AddHomeAsync());
            var type = LeaveType.Create($"Type {TestData.UniqueCode()}", null, true, false, 0, false);
            db.LeaveTypes.Add(type);
            await db.SaveChangesAsync();
            var leave = LeaveRequest.Submit(employeeId, type.Id, Monday, Monday, 1, null, DateTime.UtcNow, hasDirectManager: false);
            leave.ApproveByHr(approver, null, DateTime.UtcNow);
            db.LeaveRequests.Add(leave);
            await db.SaveChangesAsync();
        }

        Assert.True((await AtAsync(Monday, "10:00:00", a => a.FindTodayAsync()))!.IsOnLeave);
        await AtAsync(Monday, "10:00:00", a => a.CheckInAsync());
        await AtAsync(Monday, "11:00:00", a => a.CheckOutAsync());
        await AtAsync(Monday.AddDays(1), "10:00:00", a => a.CheckInAsync());

        Assert.False((await AtAsync(Monday.AddDays(1), "10:30:00", a => a.FindTodayAsync()))!.IsOnLeave);
        Assert.Equal([false, true], (await SessionsAsync()).Select(s => s.IsLate));
    }

    [DatabaseTheory]
    [InlineData(EmploymentStatus.Suspended)]
    [InlineData(null)]
    public async Task SomeoneWhoDoesNotWorkNow_CannotCheckIn(EmploymentStatus? status)
    {
        if (status is not null)
        {
            await AddEmployeeAsync(status.Value);
        }

        Assert.Null(await AtAsync(Monday, "08:00:00", a => a.FindTodayAsync()));
        Assert.False(await AtAsync(Monday, "08:00:00", a => a.CheckInAsync()));
        Assert.False(await AtAsync(Monday, "08:00:00", a => a.CheckOutAsync()));
    }

    /// <summary>Every call gets its own context, like a request.</summary>
    private async Task<T> AtAsync<T>(DateOnly date, string time, Func<IMyAttendance, Task<T>> action)
    {
        _time.Now = new DateTimeOffset(date.ToDateTime(TimeOnly.Parse(time)), TimeSpan.FromHours(3));
        await using var db = database.CreateContext();
        var clock = new CompanyClock(_time, TimeZoneInfo.FindSystemTimeZoneById("Asia/Amman"));
        var employees = new EmployeeSummaries(db);
        var missing = new MissingCheckOuts(db, employees, new UserDirectory(db), new NotificationSender(db, clock), clock);
        return await action(new MyAttendance(db, employees, missing, new SignedIn(_userId), clock));
    }

    private async Task AddEmployeeAsync(EmploymentStatus status = EmploymentStatus.Active)
    {
        await using (var db = database.CreateContext())
        {
            db.Users.Add(new() { Id = _userId, UserName = _userId, NormalizedUserName = _userId.ToUpperInvariant() });
            await db.SaveChangesAsync();
        }

        await database.AddEmployeeAsync(await database.AddHomeAsync(), userId: _userId, status: status);
    }

    private async Task<List<AttendanceSession>> SessionsAsync()
    {
        await using var db = database.CreateContext();
        return await (
            from session in db.AttendanceSessions
            join employee in db.Employees on session.EmployeeId equals employee.Id
            where employee.IdentityUserId == _userId
            orderby session.CheckInUtc
            select session).ToListAsync();
    }

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }

    private sealed class SignedIn(string userId) : ICurrentUser
    {
        public string? UserId => userId;

        public bool HasPermission(string permission) => false;
    }
}
