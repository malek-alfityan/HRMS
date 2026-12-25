using HRMS.Application.Attendance;
using HRMS.Application.Common;
using HRMS.Application.Employees.Contracts;
using HRMS.Domain.Attendance;
using HRMS.Domain.Common;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Attendance;

internal sealed class MyAttendance(
    HrmsDbContext db,
    IEmployeeSummaries employees,
    MissingCheckOuts missingCheckOuts,
    ICurrentUser currentUser,
    CompanyClock clock)
    : IMyAttendance
{
    public async Task<AttendanceDay?> FindTodayAsync(CancellationToken cancellationToken = default)
    {
        if (await FindEmployeeIdAsync(cancellationToken) is not { } employeeId)
        {
            return null;
        }

        var today = clock.Today;
        var settings = await db.WorkSettings.AsNoTracking().SingleAsync(cancellationToken);
        var sessions = await db.AttendanceSessions
            .AsNoTracking()
            .Where(s => s.EmployeeId == employeeId && s.WorkDate == today)
            .OrderBy(s => s.CheckInUtc)
            .ToListAsync(cancellationToken);

        return new AttendanceDay(
            await KindOfAsync(today, settings, cancellationToken),
            settings.WorkStart,
            settings.WorkEnd,
            [
                .. sessions.Select(s => new SessionItem(
                    clock.ToCompanyTime(s.CheckInUtc),
                    s.CheckOutUtc is { } checkOut ? clock.ToCompanyTime(checkOut) : null,
                    s.Duration,
                    s.IsLate,
                    s.IsOutsideWorkHours)),
            ]);
    }

    public async Task<bool> CheckInAsync(CancellationToken cancellationToken = default)
    {
        if (await FindEmployeeIdAsync(cancellationToken) is not { } employeeId)
        {
            return false;
        }

        // Read the clock once, so the date and the time always belong together, even at midnight.
        var utcNow = clock.UtcNow;
        var companyNow = clock.ToCompanyTime(utcNow);
        var today = DateOnly.FromDateTime(companyNow);
        var time = new TimeOnly(companyNow.Hour, companyNow.Minute); // Without seconds, as on the screen.

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        if (await FindOpenSessionAsync(employeeId, cancellationToken) is { } open)
        {
            if (open.WorkDate == today)
            {
                throw new DomainException(UserMessages.AlreadyCheckedIn);
            }

            // Saved before the new session is added: the database allows one open session for each employee.
            await missingCheckOuts.MarkAsync(open, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }

        var settings = await db.WorkSettings.AsNoTracking().SingleAsync(cancellationToken);
        var kind = await KindOfAsync(today, settings, cancellationToken);
        var isFirstToday = !await db.AttendanceSessions
            .AnyAsync(s => s.EmployeeId == employeeId && s.WorkDate == today, cancellationToken);

        db.AttendanceSessions.Add(AttendanceSession.CheckIn(
            employeeId,
            today,
            utcNow,
            isLate: isFirstToday && kind == DayKind.WorkingDay && settings.IsLate(time),
            settings.IsOutsideWorkHours(today, time, kind == DayKind.PublicHoliday)));

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.IsDuplicateKey())
        {
            // Two clicks at the same moment: the other one was first.
            throw new DomainException(UserMessages.AlreadyCheckedIn);
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> CheckOutAsync(CancellationToken cancellationToken = default)
    {
        if (await FindEmployeeIdAsync(cancellationToken) is not { } employeeId)
        {
            return false;
        }

        var utcNow = clock.UtcNow;
        var open = await FindOpenSessionAsync(employeeId, cancellationToken)
            ?? throw new DomainException(UserMessages.NotCheckedIn);

        if (open.WorkDate != DateOnly.FromDateTime(clock.ToCompanyTime(utcNow)))
        {
            throw new DomainException(UserMessages.CheckOutDayPassed);
        }

        open.CheckOut(utcNow);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task<int?> FindEmployeeIdAsync(CancellationToken cancellationToken) =>
        currentUser.UserId is { } userId ? await employees.FindWorkingEmployeeIdAsync(userId, cancellationToken) : null;

    private Task<AttendanceSession?> FindOpenSessionAsync(int employeeId, CancellationToken cancellationToken) =>
        db.AttendanceSessions.SingleOrDefaultAsync(
            s => s.EmployeeId == employeeId && s.Status == AttendanceStatus.Open, cancellationToken);

    private async Task<DayKind> KindOfAsync(DateOnly date, WorkSettings settings, CancellationToken cancellationToken)
    {
        if (await db.PublicHolidays.AnyAsync(h => h.Date == date, cancellationToken))
        {
            return DayKind.PublicHoliday;
        }

        return settings.IsWeekend(date) ? DayKind.Weekend : DayKind.WorkingDay;
    }
}
