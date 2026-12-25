using HRMS.Application.Attendance.Contracts;
using HRMS.Application.Common;
using HRMS.Application.LeaveManagement;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.LeaveManagement;

/// <summary>Everything a leave request must pass, in one place for submitting, editing and approving.</summary>
internal sealed class LeaveRequestRules(HrmsDbContext db, IWorkCalendar calendar, CompanyClock clock)
{
    /// <summary>Requests that hold their days: approved, or still waiting for an answer.</summary>
    public static readonly LeaveRequestStatus[] ActiveStatuses =
        [LeaveRequestStatus.PendingManager, LeaveRequestStatus.PendingHr, LeaveRequestStatus.Approved];

    public static readonly LeaveRequestStatus[] PendingStatuses =
        [LeaveRequestStatus.PendingManager, LeaveRequestStatus.PendingHr];

    /// <param name="current">The request as it is now, when it is being edited.</param>
    /// <returns>The number of working days.</returns>
    /// <exception cref="DomainException">With a message for the user, next to the field to change.</exception>
    public async Task<int> CheckAsync(
        int employeeId, LeaveRequestInput input, LeaveRequest? current, CancellationToken cancellationToken)
    {
        var (start, end) = (input.StartDate, input.EndDate);

        // An inactive type is not offered any more, but a request that already has it may keep it.
        var type = await db.LeaveTypes.SingleOrDefaultAsync(
                t => t.Id == input.LeaveTypeId && (t.IsActive || (current != null && t.Id == current.LeaveTypeId)), cancellationToken)
            ?? throw new DomainException(UserMessages.LeaveTypeNotAvailable, nameof(input.LeaveTypeId));

        await CheckDatesAsync(employeeId, type, input, current, cancellationToken);

        var workingDays = await calendar.ListWorkingDaysAsync(start, end, cancellationToken);
        if (workingDays.Count == 0)
        {
            throw new DomainException(UserMessages.LeaveWithoutWorkingDays, nameof(input.StartDate));
        }

        var currentId = current?.Id ?? 0;

        if (await db.LeaveRequests.AnyAsync(
                r => r.EmployeeId == employeeId && r.Id != currentId && ActiveStatuses.Contains(r.Status)
                    && r.StartDate <= end && r.EndDate >= start,
                cancellationToken))
        {
            throw new DomainException(UserMessages.LeaveOverlap, nameof(input.StartDate));
        }

        if (type.UsesBalance)
        {
            await CheckBalanceAsync(employeeId, type.Id, start.Year, workingDays.Count, currentId, cancellationToken);
        }

        if (type.CountsTowardDepartmentLimit)
        {
            var (onLeave, limit) = await GetDepartmentLoadAsync(employeeId, workingDays, cancellationToken);
            if (onLeave >= limit)
            {
                throw new DomainException(UserMessages.DepartmentLeaveLimit, nameof(input.StartDate));
            }
        }

        return workingDays.Count;
    }

    /// <summary>
    /// Checks again what may have changed since the request was submitted, and deducts the balance.
    /// The caller has a transaction and saves.
    /// </summary>
    public async Task PrepareFinalApprovalAsync(LeaveRequest request, CancellationToken cancellationToken)
    {
        // Without the lock, two approvals at the same moment could each miss the other and pass the department limit.
        await db.Database.ExecuteSqlAsync(
            $"SELECT Id FROM Departments WITH (UPDLOCK, HOLDLOCK) WHERE Id = (SELECT DepartmentId FROM Employees WHERE Id = {request.EmployeeId})",
            cancellationToken);

        var type = await db.LeaveTypes.AsNoTracking().SingleAsync(t => t.Id == request.LeaveTypeId, cancellationToken);
        var workingDays = await calendar.ListWorkingDaysAsync(request.StartDate, request.EndDate, cancellationToken);
        if (workingDays.Count == 0)
        {
            throw new DomainException(UserMessages.LeaveApprovalWithoutWorkingDays);
        }

        request.RecountWorkingDays(workingDays.Count);

        if (type.CountsTowardDepartmentLimit)
        {
            var (onLeave, limit) = await GetDepartmentLoadAsync(request.EmployeeId, workingDays, cancellationToken);
            if (onLeave >= limit)
            {
                throw new DomainException(UserMessages.LeaveApprovalDepartmentLimit);
            }
        }

        if (type.UsesBalance)
        {
            var balance = await db.LeaveBalances.SingleOrDefaultAsync(
                b => b.EmployeeId == request.EmployeeId && b.LeaveTypeId == type.Id && b.Year == request.StartDate.Year,
                cancellationToken);

            if (balance is null || balance.RemainingDays < workingDays.Count)
            {
                throw new DomainException(UserMessages.LeaveApprovalBalanceNotEnough);
            }

            balance.Deduct(workingDays.Count);
        }
    }

    private async Task CheckDatesAsync(
        int employeeId, LeaveType type, LeaveRequestInput input, LeaveRequest? current, CancellationToken cancellationToken)
    {
        var (start, end) = (input.StartDate, input.EndDate);

        if (end < start)
        {
            throw new DomainException(UserMessages.LeaveEndBeforeStart, nameof(input.EndDate));
        }

        if (end.Year != start.Year)
        {
            throw new DomainException(UserMessages.LeaveAcrossYears, nameof(input.EndDate)); // Every year has its own balance.
        }

        // A first day that was accepted when the request was submitted stays accepted while the request waits.
        var isAlreadyAccepted = current is not null && current.StartDate == start && current.LeaveTypeId == type.Id;

        if (!isAlreadyAccepted && !type.AllowsStartDate(start, clock.Today))
        {
            throw new DomainException(UserMessages.LeaveStartTooEarly, nameof(input.StartDate));
        }

        if (end > clock.Today.AddYears(1))
        {
            throw new DomainException(UserMessages.LeaveTooFarAhead, nameof(input.EndDate));
        }

        if (await db.Employees.AnyAsync(e => e.Id == employeeId && e.HireDate > start, cancellationToken))
        {
            throw new DomainException(UserMessages.LeaveBeforeHireDate, nameof(input.StartDate));
        }
    }

    private async Task CheckBalanceAsync(
        int employeeId, int typeId, int year, int days, int currentId, CancellationToken cancellationToken)
    {
        var balance = await db.LeaveBalances.AsNoTracking().SingleOrDefaultAsync(
                b => b.EmployeeId == employeeId && b.LeaveTypeId == typeId && b.Year == year, cancellationToken)
            ?? throw new DomainException(UserMessages.LeaveBalanceMissing, nameof(LeaveRequestInput.LeaveTypeId));

        var pending = await db.LeaveRequests
            .Where(r => r.EmployeeId == employeeId && r.LeaveTypeId == typeId && r.Id != currentId
                && r.StartDate.Year == year && PendingStatuses.Contains(r.Status))
            .SumAsync(r => r.WorkingDays, cancellationToken);

        if (days > balance.RemainingDays - pending)
        {
            throw new DomainException(UserMessages.LeaveBalanceNotEnough, nameof(LeaveRequestInput.EndDate));
        }
    }

    /// <summary>
    /// How many colleagues are on leave on the busiest of these days, and how many people may be.
    /// Only approved requests count, so a pending request never blocks a colleague.
    /// </summary>
    public async Task<(int OnLeave, int Limit)> GetDepartmentLoadAsync(
        int employeeId, IReadOnlyList<DateOnly> workingDays, CancellationToken cancellationToken)
    {
        var department = await (
            from employee in db.Employees
            where employee.Id == employeeId
            join d in db.Departments on employee.DepartmentId equals d.Id
            select d).AsNoTracking().SingleAsync(cancellationToken);

        var colleagues = db.Employees.Where(
            e => e.DepartmentId == department.Id && e.Id != employeeId && e.EmploymentStatus != EmploymentStatus.Terminated);
        var limit = department.MaxPeopleOnLeave(await colleagues.CountAsync(cancellationToken) + 1);

        if (workingDays.Count == 0)
        {
            return (0, limit);
        }

        var (first, last) = (workingDays[0], workingDays[^1]);
        var leaves = await (
            from request in db.LeaveRequests
            where request.Status == LeaveRequestStatus.Approved && request.StartDate <= last && request.EndDate >= first
            join type in db.LeaveTypes on request.LeaveTypeId equals type.Id
            where type.CountsTowardDepartmentLimit
            join colleague in colleagues on request.EmployeeId equals colleague.Id
            select new { request.StartDate, request.EndDate })
            .ToListAsync(cancellationToken);

        // Nobody has two requests on the same day, so every row is another person.
        return (workingDays.Max(day => leaves.Count(l => l.StartDate <= day && l.EndDate >= day)), limit);
    }
}
