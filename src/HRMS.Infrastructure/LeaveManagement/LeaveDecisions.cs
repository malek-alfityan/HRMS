using HRMS.Application.Common;
using HRMS.Application.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.LeaveManagement;

/// <summary>The answers to a request, the same for the employee and for the people who decide.</summary>
internal static class LeaveDecisions
{
    public static async Task<IReadOnlyList<LeaveDecisionItem>> ListLeaveDecisionsAsync(
        this HrmsDbContext db, int requestId, CompanyClock clock, CancellationToken cancellationToken)
    {
        // IgnoreQueryFilters: the name stays, whatever happens to the record of the approver.
        var decisions = await (
            from approval in db.LeaveApprovals
            where approval.LeaveRequestId == requestId
            join approver in db.Employees.IgnoreQueryFilters() on approval.ApproverEmployeeId equals approver.Id
            orderby approval.DecidedAtUtc, approval.Id
            select new { Approval = approval, Name = approver.FirstNameEn + " " + approver.LastNameEn })
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return
        [
            .. decisions.Select(d => new LeaveDecisionItem(
                d.Approval.Stage, d.Name, d.Approval.Decision, d.Approval.Comment, clock.ToCompanyTime(d.Approval.DecidedAtUtc))),
        ];
    }
}
