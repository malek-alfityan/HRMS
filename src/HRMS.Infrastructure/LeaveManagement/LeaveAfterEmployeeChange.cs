using HRMS.Application.Employees.Contracts;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.LeaveManagement;

/// <summary>
/// Closes the leave of someone who leaves, and tells the people who must decide from now on: when a manager is
/// suspended, leaves or moves, the requests of the team wait for the new manager or for HR.
/// </summary>
internal sealed class LeaveAfterEmployeeChange(
    HrmsDbContext db, LeaveServiceEnd serviceEnd, LeaveApprovers approvers, LeaveNotifications notifications)
    : IEmployeeChangeHandler
{
    /// <summary>For each waiting request, the accounts that could decide before the change.</summary>
    private readonly Dictionary<int, IReadOnlyList<string>> _decidersBefore = [];

    public async Task BeforeSaveAsync(EmployeeChange change, CancellationToken cancellationToken)
    {
        // The change can only affect the requests of the employee and of the people who report to them.
        var requests = await (
            from request in db.LeaveRequests
            where LeaveRequestRules.PendingStatuses.Contains(request.Status)
            join employee in db.Employees on request.EmployeeId equals employee.Id
            where employee.Id == change.EmployeeId || employee.ManagerEmployeeId == change.EmployeeId
            select request).ToListAsync(cancellationToken);

        foreach (var request in requests)
        {
            _decidersBefore[request.Id] = await approvers.ListDecidersAsync(request, cancellationToken);
        }

        if (change is { Kind: EmployeeChangeKind.ServiceEnded, LastWorkingDay: { } lastWorkingDay })
        {
            await serviceEnd.ApplyAsync(change.EmployeeId, lastWorkingDay, cancellationToken);
        }
    }

    public async Task AfterSaveAsync(EmployeeChange change, CancellationToken cancellationToken)
    {
        var ids = _decidersBefore.Keys.ToList();
        var stillWaiting = await db.LeaveRequests
            .Where(r => ids.Contains(r.Id) && LeaveRequestRules.PendingStatuses.Contains(r.Status))
            .ToListAsync(cancellationToken);

        foreach (var request in stillWaiting)
        {
            await notifications.AddWaitingAsync(request, _decidersBefore[request.Id], cancellationToken);
        }
    }
}
