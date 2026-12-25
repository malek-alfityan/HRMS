using HRMS.Application.Attendance.Contracts;
using HRMS.Application.Common;
using HRMS.Application.Employees.Contracts;
using HRMS.Application.LeaveManagement;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.LeaveManagement;

internal sealed class LeaveApprovals(
    HrmsDbContext db,
    LeaveApprovers approvers,
    LeaveRequestRules rules,
    LeaveNotifications notifications,
    IWorkCalendar calendar,
    IEmployeeSummaries employees,
    ICurrentUser currentUser,
    CompanyClock clock)
    : ILeaveApprovals
{
    public async Task<IReadOnlyList<WaitingLeave>> ListWaitingAsync(CancellationToken cancellationToken = default)
    {
        if (await FindApproverAsync(cancellationToken) is not { } approver)
        {
            return [];
        }

        var rows = await (
            from request in await approvers.WaitingForAsync(approver.UserId, cancellationToken)
            join employee in db.Employees on request.EmployeeId equals employee.Id
            join type in db.LeaveTypes on request.LeaveTypeId equals type.Id
            orderby request.StartDate, request.Id
            select new WaitingLeave(
                request.Id,
                employee.FirstNameEn + " " + employee.LastNameEn,
                type.NameEn,
                request.StartDate,
                request.EndDate,
                request.WorkingDays,
                request.SubmittedAtUtc))
            .ToListAsync(cancellationToken);

        return [.. rows.Select(row => row with { SubmittedAt = clock.ToCompanyTime(row.SubmittedAt) })];
    }

    public async Task<PagedList<DecidedLeave>> ListDecidedAsync(int page, CancellationToken cancellationToken = default)
    {
        const int pageSize = ILeaveApprovals.PageSize;
        var approverId = (await FindApproverAsync(cancellationToken))?.EmployeeId ?? 0; // Nothing was decided by 0.
        var decisions = db.LeaveApprovals.Where(a => a.ApproverEmployeeId == approverId);
        var totalCount = await decisions.CountAsync(cancellationToken);
        page = Math.Clamp(page, 1, PagedList<DecidedLeave>.PageCountFor(totalCount, pageSize));

        var items = await (
            from decision in decisions
            join request in db.LeaveRequests on decision.LeaveRequestId equals request.Id
            join employee in db.Employees.IgnoreQueryFilters() on request.EmployeeId equals employee.Id
            join type in db.LeaveTypes on request.LeaveTypeId equals type.Id
            orderby decision.DecidedAtUtc descending, decision.Id descending
            select new DecidedLeave(
                request.Id,
                employee.FirstNameEn + " " + employee.LastNameEn,
                type.NameEn,
                request.StartDate,
                request.EndDate,
                request.WorkingDays,
                decision.Decision,
                request.Status))
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedList<DecidedLeave>(items, totalCount, page, pageSize);
    }

    public async Task<LeaveApprovalDetails?> FindAsync(int id, CancellationToken cancellationToken = default)
    {
        if (await FindApproverAsync(cancellationToken) is not { } approver)
        {
            return null;
        }

        var found = await (
            from request in await approvers.VisibleToAsync(approver.UserId, approver.EmployeeId, cancellationToken)
            where request.Id == id
            join employee in db.Employees on request.EmployeeId equals employee.Id
            join department in db.Departments on employee.DepartmentId equals department.Id
            join type in db.LeaveTypes on request.LeaveTypeId equals type.Id
            select new
            {
                Request = request,
                Type = type,
                employee.EmployeeNumber,
                EmployeeName = employee.FirstNameEn + " " + employee.LastNameEn,
                Department = department.NameEn,
                employee.EmploymentStatus,
                RowVersion = EF.Property<byte[]>(request, EntityTypeBuilderExtensions.RowVersion),
            })
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);

        if (found is null)
        {
            return null;
        }

        var leave = found.Request;
        var isWaiting = await IsWaitingAsync(id, approver.UserId, cancellationToken);

        return new LeaveApprovalDetails(
            new LeaveRequestItem(id, found.Type.NameEn, leave.StartDate, leave.EndDate, leave.WorkingDays, leave.Status),
            found.EmployeeNumber,
            found.EmployeeName,
            found.Department,
            leave.Reason,
            clock.ToCompanyTime(leave.SubmittedAtUtc),
            await db.ListLeaveDecisionsAsync(id, clock, cancellationToken),
            isWaiting ? await GetFactsAsync(leave, found.Type, cancellationToken) : null,
            found.EmploymentStatus == EmploymentStatus.Suspended && LeaveRequestRules.PendingStatuses.Contains(leave.Status),
            found.RowVersion);
    }

    public async Task<bool> ApproveAsync(int id, string? comment, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        if (await FindForDecisionAsync(id, rowVersion, cancellationToken) is not var (request, approver, isManager))
        {
            return false;
        }

        var isFinal = !isManager || await approvers.IsManagerFinalAsync(approver.UserId, request.EmployeeId, cancellationToken);

        if (isFinal)
        {
            await rules.PrepareFinalApprovalAsync(request, cancellationToken);
        }

        if (isManager)
        {
            request.ApproveByManager(approver.EmployeeId, comment, clock.UtcNow, isFinal);
        }
        else
        {
            request.ApproveByHr(approver.EmployeeId, comment, clock.UtcNow);
        }

        await SaveAsync(request, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> RejectAsync(int id, string? reason, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        if (await FindForDecisionAsync(id, rowVersion, cancellationToken) is not var (request, approver, isManager))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException(UserMessages.LeaveRejectionReasonRequired, "Comment");
        }

        if (isManager)
        {
            request.RejectByManager(approver.EmployeeId, reason, clock.UtcNow);
        }
        else
        {
            request.RejectByHr(approver.EmployeeId, reason, clock.UtcNow);
        }

        await SaveAsync(request, cancellationToken);
        return true;
    }

    private async Task SaveAsync(LeaveRequest request, CancellationToken cancellationToken)
    {
        await notifications.AddAsync(request, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<(LeaveRequest Request, Approver Approver, bool IsManager)?> FindForDecisionAsync(
        int id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        if (await FindApproverAsync(cancellationToken) is not { } approver
            || await (await approvers.VisibleToAsync(approver.UserId, approver.EmployeeId, cancellationToken))
                .Include(r => r.Approvals)
                .SingleOrDefaultAsync(r => r.Id == id, cancellationToken) is not { } request)
        {
            return null;
        }

        if (!await IsWaitingAsync(id, approver.UserId, cancellationToken))
        {
            throw new DomainException(UserMessages.LeaveNotWaiting);
        }

        // Compare with the version the user opened: the employee may have edited the request since then.
        db.Entry(request).Property<byte[]>(EntityTypeBuilderExtensions.RowVersion).OriginalValue = rowVersion;

        if (request.Status == LeaveRequestStatus.PendingManager
            && !await approvers.HasAbleManagerAsync(request.EmployeeId, cancellationToken))
        {
            request.SendToHr();
        }

        return (request, approver, request.Status == LeaveRequestStatus.PendingManager);
    }

    private async Task<LeaveApprovalFacts> GetFactsAsync(LeaveRequest request, LeaveType type, CancellationToken cancellationToken)
    {
        var daysLeft = type.UsesBalance
            ? await db.LeaveBalances
                .Where(b => b.EmployeeId == request.EmployeeId && b.LeaveTypeId == type.Id && b.Year == request.StartDate.Year)
                .Select(b => (decimal?)(b.EntitledDays + b.CarriedOverDays - b.UsedDays))
                .SingleOrDefaultAsync(cancellationToken)
            : null;

        if (!type.CountsTowardDepartmentLimit)
        {
            return new LeaveApprovalFacts(daysLeft, null, null);
        }

        var days = await calendar.ListWorkingDaysAsync(request.StartDate, request.EndDate, cancellationToken);
        var (onLeave, limit) = await rules.GetDepartmentLoadAsync(request.EmployeeId, days, cancellationToken);
        return new LeaveApprovalFacts(daysLeft, onLeave, limit);
    }

    private async Task<bool> IsWaitingAsync(int id, string userId, CancellationToken cancellationToken) =>
        await (await approvers.WaitingForAsync(userId, cancellationToken)).AnyAsync(r => r.Id == id, cancellationToken);

    // A decision carries the name of an employee, so an account without an employee record cannot decide.
    private async Task<Approver?> FindApproverAsync(CancellationToken cancellationToken) =>
        currentUser.UserId is { } userId
        && await employees.FindWorkingEmployeeIdAsync(userId, cancellationToken) is { } employeeId
            ? new Approver(userId, employeeId)
            : null;

    private sealed record Approver(string UserId, int EmployeeId);
}
