using HRMS.Application.Attendance;
using HRMS.Application.Common;
using HRMS.Domain.Attendance;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Attendance;

internal sealed class AttendanceCorrections(HrmsDbContext db, CorrectionScope scope, CompanyClock clock) : IAttendanceCorrections
{
    /// <summary>The employee is still at work and will check out, so there is nothing to correct yet.</summary>
    public static bool IsInProgress(AttendanceSession session, DateOnly today) =>
        session.Status == AttendanceStatus.Open && session.WorkDate == today;

    public async Task<IReadOnlyList<CorrectableEmployee>> ListEmployeesAsync(CancellationToken cancellationToken = default) =>
        await (await scope.EmployeesAsync(cancellationToken))
            .Where(e => e.EmploymentStatus != EmploymentStatus.Terminated)
            .OrderBy(e => e.FirstNameEn)
            .ThenBy(e => e.LastNameEn)
            .ThenBy(e => e.Id)
            .Select(e => new CorrectableEmployee(e.Id, e.EmployeeNumber, e.FirstNameEn + " " + e.LastNameEn))
            .ToListAsync(cancellationToken);

    public async Task<bool> CorrectAsync(
        int sessionId, CorrectionInput input, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        var session = await db.AttendanceSessions.SingleOrDefaultAsync(s => s.Id == sessionId, cancellationToken);
        if (session is null || !await scope.IncludesAsync(session.EmployeeId, cancellationToken))
        {
            return false;
        }

        if (IsInProgress(session, clock.Today))
        {
            throw new DomainException(UserMessages.SessionInProgress);
        }

        // Compare with the version the user opened, not with the one read just now.
        db.Entry(session).Property<byte[]>(EntityTypeBuilderExtensions.RowVersion).OriginalValue = rowVersion;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var others = await LockOtherSessionsAsync(session.EmployeeId, session.WorkDate, session.Id, cancellationToken);
        var (checkInUtc, checkOutUtc) = CheckTimes(session.WorkDate, input, others);
        var oldCheckIn = clock.ToCompanyTime(session.CheckInUtc);

        session.Correct(checkInUtc, checkOutUtc, input.Reason);

        // When only the check-out was wrong, the flags stay as they were on the day, even if the work settings changed later.
        if ((oldCheckIn.Hour, oldCheckIn.Minute) != (input.CheckIn.Hour, input.CheckIn.Minute))
        {
            await ReviewDayAsync(session, others, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<int> AddAsync(
        int employeeId, DateOnly workDate, CorrectionInput input, CancellationToken cancellationToken = default)
    {
        var employee = await (await scope.EmployeesAsync(cancellationToken))
            .Where(e => e.Id == employeeId && e.EmploymentStatus != EmploymentStatus.Terminated)
            .Select(e => new { e.HireDate })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new DomainException(UserMessages.AttendanceEmployeeNotAvailable, "EmployeeId");

        if (workDate > clock.Today)
        {
            throw new DomainException(UserMessages.AttendanceDateInFuture, "WorkDate");
        }

        if (workDate < employee.HireDate)
        {
            throw new DomainException(UserMessages.AttendanceBeforeHireDate, "WorkDate");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var others = await LockOtherSessionsAsync(employeeId, workDate, exceptId: null, cancellationToken);
        var (checkInUtc, checkOutUtc) = CheckTimes(workDate, input, others);

        var session = AttendanceSession.AddByHr(
            employeeId, workDate, checkInUtc, checkOutUtc, input.Reason, isLate: false, isOutsideWorkHours: false);
        await ReviewDayAsync(session, others, cancellationToken);

        db.AttendanceSessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return session.Id;
    }

    /// <summary>The other sessions of the day. A second correction for the same employee waits here until this one is saved.</summary>
    private async Task<List<AttendanceSession>> LockOtherSessionsAsync(
        int employeeId, DateOnly workDate, int? exceptId, CancellationToken cancellationToken)
    {
        // Without the lock, two corrections at the same moment could each miss the other and overlap.
        await db.Database.ExecuteSqlAsync(
            $"SELECT Id FROM Employees WITH (UPDLOCK, HOLDLOCK) WHERE Id = {employeeId}", cancellationToken);

        return await db.AttendanceSessions
            .Where(s => s.EmployeeId == employeeId && s.WorkDate == workDate && s.Id != exceptId)
            .ToListAsync(cancellationToken);
    }

    private (DateTime CheckInUtc, DateTime CheckOutUtc) CheckTimes(
        DateOnly workDate, CorrectionInput input, List<AttendanceSession> others)
    {
        if (input.CheckOut <= input.CheckIn)
        {
            throw new DomainException(UserMessages.CheckOutBeforeCheckIn, nameof(input.CheckOut));
        }

        var checkInUtc = clock.ToUtc(workDate, input.CheckIn);
        var checkOutUtc = clock.ToUtc(workDate, input.CheckOut);

        if (checkOutUtc > clock.UtcNow)
        {
            throw new DomainException(UserMessages.CheckOutInFuture, nameof(input.CheckOut));
        }

        if (others.Any(s => s.Overlaps(checkInUtc, checkOutUtc)))
        {
            throw new DomainException(UserMessages.SessionsOverlap);
        }

        return (checkInUtc, checkOutUtc);
    }

    /// <summary>Only the first session of a day can be late, so a new first session also changes the one after it.</summary>
    private async Task ReviewDayAsync(AttendanceSession changed, List<AttendanceSession> others, CancellationToken cancellationToken)
    {
        var rules = await WorkDayRules.LoadAsync(db, changed.EmployeeId, changed.WorkDate, cancellationToken);
        var first = others.Append(changed).MinBy(s => s.CheckInUtc);

        foreach (var session in others.Append(changed))
        {
            var checkIn = clock.ToCompanyTime(session.CheckInUtc);
            session.Review(rules.IsLate(checkIn, session == first), rules.IsOutsideWorkHours(checkIn));
        }
    }
}
