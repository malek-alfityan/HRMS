using HRMS.Application.Attendance.Contracts;
using HRMS.Application.Common;
using HRMS.Application.Reporting;
using HRMS.Domain.Attendance;
using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Reporting;

/// <summary>
/// Counts the days and hours of each employee in a period (docs/decisions/0003). SQL Server does the counting.
/// The dashboard and the attendance summary both use it, so they cannot differ.
/// </summary>
internal sealed class AttendanceSummary(HrmsDbContext db, IWorkCalendar calendar, CompanyClock clock)
{
    /// <returns>By employee id. Someone without any day or record in the period is not in it.</returns>
    public async Task<IReadOnlyDictionary<int, AttendanceTotals>> CountAsync(
        IQueryable<Employee> employees, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var today = clock.Today;

        // Nothing happened before the first hire or after today, so a very long period costs nothing extra.
        if (await employees.MinAsync(e => (DateOnly?)e.HireDate, cancellationToken) is not { } firstHire)
        {
            return new Dictionary<int, AttendanceTotals>();
        }

        var first = from > firstHire ? from : firstHire;
        var last = to < today ? to : today;
        var days = (await calendar.ListWorkingDaysAsync(first, last, cancellationToken)).ToList();
        var pastDays = days.Where(day => day < today).ToList(); // Today is not over: people can still come.

        var sessions =
            from session in db.AttendanceSessions
            join employee in employees on session.EmployeeId equals employee.Id
            where session.WorkDate >= first && session.WorkDate <= last
            select session;
        var onWorkingDays = sessions.Where(s => days.Contains(s.WorkDate));

        var present = await CountAsync(
            onWorkingDays.Select(s => new { s.EmployeeId, s.WorkDate }).Distinct().Select(day => day.EmployeeId));
        var late = await CountAsync(
            onWorkingDays.Where(s => s.IsLate).Select(s => new { s.EmployeeId, s.WorkDate }).Distinct().Select(day => day.EmployeeId));

        var approvedLeave = db.LeaveRequests.Where(r => r.Status == LeaveRequestStatus.Approved);

        // The conditions stand inside Where, because EF Core cannot join a table with a bare list.
        // A suspension comes before leave, the same as for the numbers of today on the dashboard.
        var onLeave = await CountAsync(employees
            .SelectMany(e => days.Where(day =>
                approvedLeave.Any(r => r.EmployeeId == e.Id && r.StartDate <= day && r.EndDate >= day)
                && !e.Suspensions.Any(s => s.StartDate <= day && (s.EndedOn == null || s.EndedOn > day))
                && !db.AttendanceSessions.Any(s => s.EmployeeId == e.Id && s.WorkDate == day)), (e, day) => e.Id));

        var suspended = await CountAsync(employees
            .SelectMany(e => days.Where(day =>
                e.Suspensions.Any(s => s.StartDate <= day && (s.EndedOn == null || s.EndedOn > day))
                && !db.AttendanceSessions.Any(s => s.EmployeeId == e.Id && s.WorkDate == day)), (e, day) => e.Id));

        var absent = await CountAsync(employees
            .Where(e => e.IdentityUserId != null) // Without an account nobody can check in.
            .SelectMany(e => pastDays.Where(day =>
                e.HireDate <= day
                && (e.EndDate == null || e.EndDate >= day)
                && DateOnly.FromDateTime(e.CreatedAtUtc) < day
                && !e.Suspensions.Any(s => s.StartDate <= day && (s.EndedOn == null || s.EndedOn > day))
                && !approvedLeave.Any(r => r.EmployeeId == e.Id && r.StartDate <= day && r.EndDate >= day)
                && !db.AttendanceSessions.Any(s => s.EmployeeId == e.Id && s.WorkDate == day)), (e, day) => e.Id));

        // Counts the minutes between the two times as they are on the screen, the same as AttendanceSession.Duration.
        var records = await sessions
            .GroupBy(s => s.EmployeeId)
            .Select(group => new
            {
                EmployeeId = group.Key,
                Minutes = group.Sum(s => (long?)EF.Functions.DateDiffMinute(s.CheckInUtc, s.CheckOutUtc)) ?? 0,
                MissingCheckOuts = group.Count(s => s.Status == AttendanceStatus.MissingCheckOut),
            })
            .ToDictionaryAsync(row => row.EmployeeId, cancellationToken);

        var workDay = await db.WorkSettings.Select(s => new { s.WorkStart, s.WorkEnd }).SingleAsync(cancellationToken);
        var workDayMinutes = (long)(workDay.WorkEnd - workDay.WorkStart).TotalMinutes;
        var partTime = employees.Where(e => e.EmploymentType == EmploymentType.PartTime).Select(e => e.Id);
        var partTimeIds = await partTime.ToHashSetAsync(cancellationToken);

        // Extra time on one day does not make up for another day. Someone on leave or suspended had no hours to do,
        // also when they checked in on that day.
        var tooShort = await onWorkingDays
            .Where(s => s.WorkDate < today
                && !partTime.Contains(s.EmployeeId)
                && !approvedLeave.Any(r => r.EmployeeId == s.EmployeeId && r.StartDate <= s.WorkDate && r.EndDate >= s.WorkDate)
                && !db.Suspensions.Any(p => p.EmployeeId == s.EmployeeId
                    && p.StartDate <= s.WorkDate && (p.EndedOn == null || p.EndedOn > s.WorkDate)))
            .GroupBy(s => new { s.EmployeeId, s.WorkDate })
            .Where(day => day.All(s => s.CheckOutUtc != null))
            .Select(day => new
            {
                day.Key.EmployeeId,
                Minutes = workDayMinutes - day.Sum(s => (long)EF.Functions.DateDiffMinute(s.CheckInUtc, s.CheckOutUtc!.Value)),
            })
            .Where(day => day.Minutes > 0)
            .GroupBy(day => day.EmployeeId)
            .Select(group => new { group.Key, Minutes = group.Sum(day => day.Minutes) })
            .ToDictionaryAsync(row => row.Key, row => row.Minutes, cancellationToken);

        return present.Keys.Union(absent.Keys).Union(onLeave.Keys).Union(suspended.Keys).Union(records.Keys)
            .ToDictionary(id => id, id => new AttendanceTotals(
                present.GetValueOrDefault(id),
                late.GetValueOrDefault(id),
                absent.GetValueOrDefault(id),
                onLeave.GetValueOrDefault(id),
                suspended.GetValueOrDefault(id),
                TimeSpan.FromMinutes(records.GetValueOrDefault(id)?.Minutes ?? 0),
                TimeSpan.FromMinutes(MissingMinutes(id)),
                records.GetValueOrDefault(id)?.MissingCheckOuts ?? 0));

        long MissingMinutes(int id) =>
            partTimeIds.Contains(id) ? 0 : tooShort.GetValueOrDefault(id) + (absent.GetValueOrDefault(id) * workDayMinutes);

        // One id for each day to count.
        Task<Dictionary<int, int>> CountAsync(IQueryable<int> employeeIds) =>
            employeeIds
                .GroupBy(id => id)
                .Select(group => new { group.Key, Count = group.Count() })
                .ToDictionaryAsync(row => row.Key, row => row.Count, cancellationToken);
    }
}
