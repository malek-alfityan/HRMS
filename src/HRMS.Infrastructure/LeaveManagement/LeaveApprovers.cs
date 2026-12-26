using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.LeaveManagement;

/// <summary>
/// Who decides on whose leave. The rule is here once, for the pages, the decisions and the notifications:
/// the direct manager first, then HR. When the manager works in HR, or the employee is the HR Manager, the manager's
/// answer is enough. Requests of HR users never go to their colleagues or their team, only to an HR Manager.
/// The request of a suspended employee waits for nobody until they come back.
/// </summary>
internal sealed class LeaveApprovers(HrmsDbContext db, IUserDirectory users)
{
    private People? _people;

    /// <summary>The requests that wait for this user now.</summary>
    public async Task<IQueryable<LeaveRequest>> WaitingForAsync(string userId, CancellationToken cancellationToken)
    {
        var people = await LoadAsync(cancellationToken);
        var managers = AbleManagers(people);
        var decidesForHr = people.Hr.Contains(userId);
        var isHrManager = people.HrManagers.Contains(userId);

        return
            from request in db.LeaveRequests
            where request.Status == LeaveRequestStatus.PendingManager || request.Status == LeaveRequestStatus.PendingHr
            join employee in db.Employees.Working() on request.EmployeeId equals employee.Id
            where employee.IdentityUserId != userId
            where request.Status == LeaveRequestStatus.PendingManager && managers.Any(m => m.Id == employee.ManagerEmployeeId)
                ? managers.Any(m => m.Id == employee.ManagerEmployeeId && m.IdentityUserId == userId)
                : employee.IdentityUserId != null && people.Hr.Contains(employee.IdentityUserId) ? isHrManager : decidesForHr
            select request;
    }

    /// <summary>The requests that wait for a direct manager now, whoever it is. The other pending ones wait for HR.</summary>
    public async Task<IQueryable<LeaveRequest>> WaitingForManagersAsync(CancellationToken cancellationToken)
    {
        var managers = AbleManagers(await LoadAsync(cancellationToken));

        return
            from request in db.LeaveRequests
            where request.Status == LeaveRequestStatus.PendingManager
            join employee in db.Employees on request.EmployeeId equals employee.Id
            where managers.Any(m => m.Id == employee.ManagerEmployeeId)
            select request;
    }

    /// <summary>The requests this user may open: of the people they decide for, and those they decided before.</summary>
    public async Task<IQueryable<LeaveRequest>> VisibleToAsync(string userId, int employeeId, CancellationToken cancellationToken)
    {
        var people = await LoadAsync(cancellationToken);
        var managers = AbleManagers(people);
        var decidesForHr = people.Hr.Contains(userId);
        var isHrManager = people.HrManagers.Contains(userId);

        return
            from request in db.LeaveRequests
            join employee in db.Employees on request.EmployeeId equals employee.Id
            where employee.Id != employeeId
            where managers.Any(m => m.Id == employee.ManagerEmployeeId && m.Id == employeeId)
                || (employee.IdentityUserId != null && people.Hr.Contains(employee.IdentityUserId) ? isHrManager : decidesForHr)
                || request.Approvals.Any(a => a.ApproverEmployeeId == employeeId)
            select request;
    }

    /// <summary>True when the direct manager can decide now: they work, have an account, and their role allows it.</summary>
    public async Task<bool> HasAbleManagerAsync(int employeeId, CancellationToken cancellationToken)
    {
        var managers = AbleManagers(await LoadAsync(cancellationToken));
        return await db.Employees.AnyAsync(
            e => e.Id == employeeId && managers.Any(m => m.Id == e.ManagerEmployeeId), cancellationToken);
    }

    /// <summary>An HR Manager without a manager and without a second HR Manager has nobody who can decide.</summary>
    public async Task EnsureSomeoneCanDecideAsync(int employeeId, CancellationToken cancellationToken)
    {
        var people = await LoadAsync(cancellationToken);
        var userId = await FindUserIdAsync(employeeId, cancellationToken);

        if (userId is not null
            && people.HrManagers.Contains(userId)
            && !await HasAbleManagerAsync(employeeId, cancellationToken)
            && !await WorkingWithAccount().AnyAsync(
                e => e.Id != employeeId && people.HrManagers.Contains(e.IdentityUserId!), cancellationToken))
        {
            throw new DomainException(UserMessages.LeaveWithoutApprover);
        }
    }

    /// <summary>True when no HR approval follows the one of this manager.</summary>
    public async Task<bool> IsManagerFinalAsync(string managerUserId, int employeeId, CancellationToken cancellationToken)
    {
        var people = await LoadAsync(cancellationToken);
        return people.Hr.Contains(managerUserId)
            || (await FindUserIdAsync(employeeId, cancellationToken) is { } userId && people.HrManagers.Contains(userId));
    }

    /// <summary>The accounts that can decide on this request now.</summary>
    public async Task<IReadOnlyList<string>> ListDecidersAsync(LeaveRequest request, CancellationToken cancellationToken)
    {
        if (!await db.Employees.Working().AnyAsync(e => e.Id == request.EmployeeId, cancellationToken))
        {
            return [];
        }

        var people = await LoadAsync(cancellationToken);

        if (request.Status == LeaveRequestStatus.PendingManager)
        {
            var managers = AbleManagers(people);
            var manager = await db.Employees
                .Where(e => e.Id == request.EmployeeId)
                .SelectMany(e => managers.Where(m => m.Id == e.ManagerEmployeeId))
                .Select(m => m.IdentityUserId!)
                .ToListAsync(cancellationToken);

            if (manager.Count > 0)
            {
                return manager;
            }
        }

        var userId = await FindUserIdAsync(request.EmployeeId, cancellationToken);
        var hr = userId is not null && people.Hr.Contains(userId) ? people.HrManagers : people.Hr;

        return await WorkingWithAccount()
            .Where(e => e.Id != request.EmployeeId && hr.Contains(e.IdentityUserId!))
            .Select(e => e.IdentityUserId!)
            .ToListAsync(cancellationToken);
    }

    private IQueryable<Employee> AbleManagers(People people) =>
        WorkingWithAccount().Where(m => people.Approvers.Contains(m.IdentityUserId!));

    private IQueryable<Employee> WorkingWithAccount() =>
        db.Employees.Working().Where(e => e.IdentityUserId != null);

    private Task<string?> FindUserIdAsync(int employeeId, CancellationToken cancellationToken) =>
        db.Employees.Where(e => e.Id == employeeId).Select(e => e.IdentityUserId).SingleOrDefaultAsync(cancellationToken);

    // Read once for each request: a page asks several questions.
    private async Task<People> LoadAsync(CancellationToken cancellationToken) =>
        _people ??= new People(
            [.. await users.ListUserIdsWithAsync(Permissions.ApproveLeave, cancellationToken)],
            [.. await users.ListUserIdsWithAsync(Permissions.ApproveLeaveAsHr, cancellationToken)],
            [.. await users.ListUserIdsWithAsync(Permissions.ManageLeavePolicies, cancellationToken)]);

    private sealed record People(List<string> Approvers, List<string> Hr, List<string> HrManagers);
}
