using HRMS.Application.Common;
using HRMS.Application.Employees.Contracts;
using HRMS.Application.LeaveManagement;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.LeaveManagement;

internal sealed class MyLeaveRequests(
    HrmsDbContext db,
    LeaveRequestRules rules,
    LeaveApprovers approvers,
    LeaveNotifications notifications,
    IEmployeeSummaries employees,
    ICurrentUser currentUser,
    CompanyClock clock)
    : IMyLeaveRequests
{
    public async Task<IReadOnlyList<LeaveChoice>> ListChoicesAsync(int? requestId = null, CancellationToken cancellationToken = default)
    {
        if (await FindEmployeeIdAsync(cancellationToken) is not { } employeeId)
        {
            return [];
        }

        var thisYear = clock.Today.Year;
        int[] years = [thisYear - 1, thisYear, thisYear + 1];
        var requests = db.LeaveRequests.Where(r => r.EmployeeId == employeeId);

        var types = await db.LeaveTypes
            .Where(t => t.IsActive || requests.Any(r => r.Id == requestId && r.LeaveTypeId == t.Id))
            .OrderBy(t => t.NameEn)
            .Select(t => new { t.Id, t.NameEn, t.UsesBalance })
            .ToListAsync(cancellationToken);
        var daysLeft = await db.LeaveBalances.AsNoTracking()
            .Where(b => b.EmployeeId == employeeId && years.Contains(b.Year))
            .ToDictionaryAsync(b => (b.LeaveTypeId, b.Year), b => b.RemainingDays, cancellationToken);
        var pending = await requests
            .Where(r => r.Id != requestId && LeaveRequestRules.PendingStatuses.Contains(r.Status))
            .GroupBy(r => new { r.LeaveTypeId, r.StartDate.Year })
            .Select(group => new { group.Key, Days = group.Sum(r => r.WorkingDays) })
            .ToDictionaryAsync(group => (group.Key.LeaveTypeId, group.Key.Year), group => group.Days, cancellationToken);

        return [.. types.Select(t => new LeaveChoice(t.Id, t.NameEn, t.UsesBalance, t.UsesBalance ? [.. years.Select(y => YearOf(t.Id, y))] : []))];

        LeaveYear YearOf(int typeId, int year)
        {
            var pendingDays = pending.GetValueOrDefault((typeId, year));
            return new LeaveYear(year, daysLeft.TryGetValue((typeId, year), out var left) ? left - pendingDays : null, pendingDays);
        }
    }

    public async Task<PagedList<LeaveRequestItem>> ListAsync(
        int page = 1, int pageSize = IMyLeaveRequests.PageSize, CancellationToken cancellationToken = default)
    {
        var requests = await OwnAsync(cancellationToken);
        var totalCount = await requests.CountAsync(cancellationToken);
        page = Math.Clamp(page, 1, PagedList<LeaveRequestItem>.PageCountFor(totalCount, pageSize));

        var items = await (
            from request in requests
            join type in db.LeaveTypes on request.LeaveTypeId equals type.Id
            orderby request.StartDate descending, request.Id descending
            select new LeaveRequestItem(
                request.Id, type.NameEn, request.StartDate, request.EndDate, request.WorkingDays, request.Status))
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedList<LeaveRequestItem>(items, totalCount, page, pageSize);
    }

    public async Task<LeaveRequestDetails?> FindAsync(int id, CancellationToken cancellationToken = default)
    {
        var found = await (
            from request in (await OwnAsync(cancellationToken)).Include(r => r.Approvals)
            where request.Id == id
            join type in db.LeaveTypes on request.LeaveTypeId equals type.Id
            select new
            {
                Request = request,
                Type = type.NameEn,
                RowVersion = EF.Property<byte[]>(request, EntityTypeBuilderExtensions.RowVersion),
            })
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);

        return found is null
            ? null
            : new LeaveRequestDetails(
                new LeaveRequestItem(
                    id, found.Type, found.Request.StartDate, found.Request.EndDate, found.Request.WorkingDays, found.Request.Status),
                found.Request.LeaveTypeId,
                found.Request.Reason,
                clock.ToCompanyTime(found.Request.SubmittedAtUtc),
                await db.ListLeaveDecisionsAsync(id, clock, cancellationToken),
                found.Request.CanBeChangedByOwner,
                found.RowVersion);
    }

    public async Task<SubmittedLeave?> SubmitAsync(LeaveRequestInput input, CancellationToken cancellationToken = default)
    {
        if (await FindEmployeeIdAsync(cancellationToken) is not { } employeeId)
        {
            return null;
        }

        await approvers.EnsureSomeoneCanDecideAsync(employeeId, cancellationToken);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.LockEmployeeAsync(employeeId, cancellationToken);

        var workingDays = await rules.CheckAsync(employeeId, input, current: null, cancellationToken);
        var hasManager = await approvers.HasAbleManagerAsync(employeeId, cancellationToken);
        var request = LeaveRequest.Submit(
            employeeId, input.LeaveTypeId, input.StartDate, input.EndDate, workingDays, input.Reason, clock.UtcNow, hasManager);

        db.LeaveRequests.Add(request);
        await db.SaveChangesAsync(cancellationToken); // The notification needs the id of the request.
        await notifications.AddAsync(request, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new SubmittedLeave(request.Id, workingDays);
    }

    public async Task<bool> UpdateAsync(
        int id, LeaveRequestInput input, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        if (await FindForChangeAsync(id, rowVersion, cancellationToken) is not { } request)
        {
            return false;
        }

        request.EnsureOwnerCanChange();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.LockEmployeeAsync(request.EmployeeId, cancellationToken);

        var workingDays = await rules.CheckAsync(request.EmployeeId, input, request, cancellationToken);
        request.Update(input.LeaveTypeId, input.StartDate, input.EndDate, workingDays, input.Reason);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> CancelAsync(int id, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        if (await FindForChangeAsync(id, rowVersion, cancellationToken) is not { } request)
        {
            return false;
        }

        request.Cancel();
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task<LeaveRequest?> FindForChangeAsync(int id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        // With the decisions: the request may be changed only while there are none.
        var request = await (await OwnAsync(cancellationToken))
            .Include(r => r.Approvals)
            .SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

        if (request is not null)
        {
            // Compare with the version the user opened, not with the one read just now.
            db.Entry(request).Property<byte[]>(EntityTypeBuilderExtensions.RowVersion).OriginalValue = rowVersion;
        }

        return request;
    }

    private async Task<IQueryable<LeaveRequest>> OwnAsync(CancellationToken cancellationToken)
    {
        var employeeId = await FindEmployeeIdAsync(cancellationToken) ?? 0; // No request belongs to 0.
        return db.LeaveRequests.Where(r => r.EmployeeId == employeeId);
    }

    private async Task<int?> FindEmployeeIdAsync(CancellationToken cancellationToken) =>
        currentUser.UserId is { } userId ? await employees.FindWorkingEmployeeIdAsync(userId, cancellationToken) : null;
}
