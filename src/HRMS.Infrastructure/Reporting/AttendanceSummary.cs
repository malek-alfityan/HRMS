using HRMS.Application.Attendance.Contracts;
using HRMS.Application.Common;
using HRMS.Application.Reporting;
using HRMS.Domain.Attendance;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Reporting;

/// <summary>Counts the days and hours of a period (docs/decisions/0003). SQL Server does the counting.</summary>
internal sealed class AttendanceSummary(HrmsDbContext db, ReportScope scope, IWorkCalendar calendar, CompanyClock clock)
{
    public async Task<AttendanceTotals> CountAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var employees = await scope.EmployeesAsync(cancellationToken);
        var today = clock.Today;

        // Nothing happened before the first hire or after today, so a very long period costs nothing extra.
        if (await employees.MinAsync(e => (DateOnly?)e.HireDate, cancellationToken) is not { } firstHire)
        {
            return AttendanceTotals.None;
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

        var present = await onWorkingDays
            .Select(s => new { s.EmployeeId, s.WorkDate }).Distinct().CountAsync(cancellationToken);
        var late = await onWorkingDays
            .Where(s => s.IsLate).Select(s => new { s.EmployeeId, s.WorkDate }).Distinct().CountAsync(cancellationToken);

        var approvedLeave = db.LeaveRequests.Where(r => r.Status == LeaveRequestStatus.Approved);

        // The conditions stand inside Where, because EF Core cannot join a table with a bare list.
        // A suspension comes before leave, the same as for the numbers of today on the dashboard.
        var onLeave = await employees
            .SelectMany(e => days.Where(day =>
                approvedLeave.Any(r => r.EmployeeId == e.Id && r.StartDate <= day && r.EndDate >= day)
                && !e.Suspensions.Any(s => s.StartDate <= day && (s.EndedOn == null || s.EndedOn > day))
                && !db.AttendanceSessions.Any(s => s.EmployeeId == e.Id && s.WorkDate == day)))
            .CountAsync(cancellationToken);

        var suspended = await employees
            .SelectMany(e => days.Where(day =>
                e.Suspensions.Any(s => s.StartDate <= day && (s.EndedOn == null || s.EndedOn > day))
                && !db.AttendanceSessions.Any(s => s.EmployeeId == e.Id && s.WorkDate == day)))
            .CountAsync(cancellationToken);

        var absent = await employees
            .Where(e => e.IdentityUserId != null) // Without an account nobody can check in.
            .SelectMany(e => pastDays.Where(day =>
                e.HireDate <= day
                && (e.EndDate == null || e.EndDate >= day)
                && DateOnly.FromDateTime(e.CreatedAtUtc) < day
                && !e.Suspensions.Any(s => s.StartDate <= day && (s.EndedOn == null || s.EndedOn > day))
                && !approvedLeave.Any(r => r.EmployeeId == e.Id && r.StartDate <= day && r.EndDate >= day)
                && !db.AttendanceSessions.Any(s => s.EmployeeId == e.Id && s.WorkDate == day)))
            .CountAsync(cancellationToken);

        // Counts the minutes between the two times as they are on the screen, the same as AttendanceSession.Duration.
        var minutes = await sessions.SumAsync(
            s => (long?)EF.Functions.DateDiffMinute(s.CheckInUtc, s.CheckOutUtc), cancellationToken) ?? 0;
        var missingCheckOuts = await sessions.CountAsync(
            s => s.Status == AttendanceStatus.MissingCheckOut, cancellationToken);

        return new AttendanceTotals(present, late, absent, onLeave, suspended, TimeSpan.FromMinutes(minutes), missingCheckOuts);
    }
}
