using System.Net;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.Notifications.Contracts;
using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Web;

/// <summary>A public holiday that is added or deleted when leave on that day is already approved.</summary>
[Collection(DatabaseCollection.Name)]
public class HolidayLeaveTests(TestDatabase database) : WebTest
{
    private static readonly int Year = DateTime.UtcNow.Year + 1;

    [DatabaseFact]
    public async Task Holiday_GivesTheDayBack_AndTakesItAgainWhenDeleted()
    {
        var sunday = SundayOf(9);
        var (hr, _) = await AddSignedInUserAsync(Roles.HRManager);
        var user = await AddUserAsync(Roles.Employee);
        var employee = await database.AddEmployeeAsync(await database.AddHomeAsync(), userId: user.Id);
        var leave = await AddLeaveAsync(employee, sunday, days: 5, balance: 5);
        var single = await AddLeaveAsync(employee, sunday.AddDays(9), days: 1, balance: 1);
        var pending = await AddLeaveAsync(employee, sunday.AddDays(7), days: 1, balance: 1, isApproved: false);

        // Tuesday to Saturday: three of the days are work days.
        await AddHolidayAsync(hr, sunday.AddDays(2), sunday.AddDays(6));
        Assert.Equal((2, 2m), await StateAsync(leave));
        Assert.Equal([NotificationKeys.OwnLeaveHolidayAdded], await NotificationsAsync(user.Id, leave));

        // The whole leave became a holiday. It stays, without days.
        await AddHolidayAsync(hr, sunday.AddDays(9), sunday.AddDays(9));
        Assert.Equal((0, 0m), await StateAsync(single));

        await AddHolidayAsync(hr, sunday.AddDays(7), sunday.AddDays(7));
        Assert.Equal((1, 0m), await StateAsync(pending)); // Counted again when it is approved.
        Assert.Empty(await NotificationsAsync(user.Id, pending));

        Assert.Equal(HttpStatusCode.Redirect, (await DeleteHolidayAsync(hr, sunday.AddDays(3))).StatusCode);
        Assert.Equal((3, 3m), await StateAsync(leave));
        Assert.Equal(HttpStatusCode.Redirect, (await DeleteHolidayAsync(hr, sunday.AddDays(5))).StatusCode); // A Friday.
        Assert.Equal((3, 3m), await StateAsync(leave));
        Assert.Equal(
            [NotificationKeys.OwnLeaveHolidayAdded, NotificationKeys.OwnLeaveHolidayDeleted], await NotificationsAsync(user.Id, leave));
    }

    [DatabaseFact]
    public async Task Holiday_CannotBeDeleted_WhenTheReturnedDayWasUsed()
    {
        var sunday = SundayOf(10);
        var (hr, _) = await AddSignedInUserAsync(Roles.HRManager);
        var employee = await database.AddEmployeeAsync(await database.AddHomeAsync());
        var leave = await AddLeaveAsync(employee, sunday, days: 2, balance: 2);
        await AddHolidayAsync(hr, sunday, sunday);
        await using (var db = database.CreateContext())
        {
            (await db.LeaveBalances.SingleAsync(b => b.EmployeeId == employee)).Deduct(1);
            await db.SaveChangesAsync();
        }

        var html = await HtmlAsync(await DeleteHolidayAsync(hr, sunday));

        Assert.Contains(UserMessages.HolidayDeleteNeedsBalance("Sami User"), html);
        Assert.Equal((1, 2m), await StateAsync(leave));
        await using var after = database.CreateContext();
        Assert.True(await after.PublicHolidays.AnyAsync(h => h.Date == sunday));
    }

    [DatabaseFact]
    public async Task ChangedWeekend_DoesNotChangeApprovedLeave()
    {
        // Approved when Sunday was a weekend day, so it counts one day less than it would now.
        var sunday = SundayOf(11);
        var (hr, _) = await AddSignedInUserAsync(Roles.HRManager);
        var employee = await database.AddEmployeeAsync(await database.AddHomeAsync());
        var leave = await AddLeaveAsync(employee, sunday, days: 5, balance: 5, workingDays: 3);

        await AddHolidayAsync(hr, sunday.AddDays(1), sunday.AddDays(1));

        Assert.Equal((3, 3m), await StateAsync(leave));
    }

    [DatabaseFact]
    public async Task Holiday_AfterASuspension_ChangesOnlyTheDaysThatStillCount()
    {
        var sunday = SundayOf(8);
        var (hr, _) = await AddSignedInUserAsync(Roles.HRManager);
        var employee = await database.AddEmployeeAsync(await database.AddHomeAsync(), status: EmploymentStatus.Suspended);
        await using (var db = database.CreateContext())
        {
            // Sunday and Monday, already returned to the balance.
            await db.Suspensions.Where(s => s.EmployeeId == employee).ExecuteUpdateAsync(set => set
                .SetProperty(s => s.StartDate, sunday)
                .SetProperty(s => s.EndedOn, sunday.AddDays(2)));
        }

        var leave = await AddLeaveAsync(employee, sunday, days: 5, balance: 5, workingDays: 3);

        await AddHolidayAsync(hr, sunday, sunday);
        Assert.Equal((3, 3m), await StateAsync(leave));
        await AddHolidayAsync(hr, sunday.AddDays(2), sunday.AddDays(2));
        Assert.Equal((2, 2m), await StateAsync(leave));
        Assert.Equal(HttpStatusCode.Redirect, (await DeleteHolidayAsync(hr, sunday)).StatusCode);
        Assert.Equal((2, 2m), await StateAsync(leave));
    }

    private static DateOnly SundayOf(int month) =>
        Enumerable.Range(1, 7).Select(day => new DateOnly(Year, month, day)).Single(d => d.DayOfWeek == DayOfWeek.Sunday);

    private async Task<int> AddLeaveAsync(
        int employeeId, DateOnly start, int days, decimal balance, bool isApproved = true, int? workingDays = null)
    {
        var approver = await database.AddEmployeeAsync(await database.AddHomeAsync());
        await using var db = database.CreateContext();
        var type = LeaveType.Create($"Type {TestData.UniqueCode()}", null, true, true, 14, false);
        db.LeaveTypes.Add(type);
        await db.SaveChangesAsync();
        var counted = workingDays ?? days;
        var ownBalance = LeaveBalance.Create(employeeId, type.Id, Year, balance);
        var request = LeaveRequest.Submit(
            employeeId, type.Id, start, start.AddDays(days - 1), counted, null, DateTime.UtcNow, hasDirectManager: false);
        if (isApproved)
        {
            request.ApproveByHr(approver, null, DateTime.UtcNow);
            ownBalance.Deduct(counted);
        }

        db.AddRange(ownBalance, request);
        await db.SaveChangesAsync();
        return request.Id;
    }

    private static async Task AddHolidayAsync(HttpClient hr, DateOnly from, DateOnly to)
    {
        var response = await PostFormAsync(hr, "/PublicHolidays/Create", "/PublicHolidays/Create", new()
        {
            ["NameEn"] = "Late holiday",
            ["From"] = $"{from:yyyy-MM-dd}",
            ["To"] = $"{to:yyyy-MM-dd}",
        });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private async Task<HttpResponseMessage> DeleteHolidayAsync(HttpClient hr, DateOnly date)
    {
        await using var db = database.CreateContext();
        var url = $"/PublicHolidays/Delete/{await db.PublicHolidays.Where(h => h.Date == date).Select(h => h.Id).SingleAsync()}";
        return await PostFormAsync(hr, url, url, []);
    }

    private async Task<(int WorkingDays, decimal UsedDays)> StateAsync(int requestId)
    {
        await using var db = database.CreateContext();
        var request = await db.LeaveRequests.SingleAsync(r => r.Id == requestId);
        var balance = await db.LeaveBalances.SingleAsync(b => b.LeaveTypeId == request.LeaveTypeId);
        return (request.WorkingDays, balance.UsedDays);
    }

    private async Task<List<string>> NotificationsAsync(string userId, int requestId)
    {
        await using var db = database.CreateContext();
        return await db.Notifications.Where(n => n.RecipientUserId == userId && n.RelatedId == requestId)
            .OrderBy(n => n.Id).Select(n => n.MessageKey).ToListAsync();
    }
}
