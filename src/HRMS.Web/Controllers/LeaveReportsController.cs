using HRMS.Application.Audit.Contracts;
using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.LeaveManagement;
using HRMS.Application.Organization;
using HRMS.Application.Reporting;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

using static HRMS.Web.Localization.Texts;

namespace HRMS.Web.Controllers;

/// <summary>The reports about leave (FR-07). They need their own permission: an HR Officer has only the other reports.</summary>
[Authorize(Policy = Permissions.ViewLeaveReports)]
[Route("Reports/[action]")]
public class LeaveReportsController(
    ILeaveReports reports,
    IDepartmentService departments,
    ILeaveTypeService leaveTypes,
    ICurrentUser currentUser,
    IAuditLogger auditLogger,
    CompanyClock clock,
    IExceptionTranslator exceptionTranslator)
    : ReportPageController(auditLogger, currentUser, exceptionTranslator)
{
    [HttpGet]
    public async Task<IActionResult> LeaveRequests(
        DateOnly? from,
        DateOnly? to,
        int? departmentId,
        int? leaveTypeId,
        LeaveReportStatus status,
        bool export,
        CancellationToken cancellationToken,
        LeaveReportSort sort = LeaveReportSort.Requested,
        bool descending = true,
        int page = 1)
    {
        var query = new LeaveRequestsQuery
        {
            Period = ReportPeriod.Create(from, to, clock.Today),
            DepartmentId = departmentId,
            LeaveTypeId = leaveTypeId,
            Status = status,
            Sort = sort,
            Descending = descending,
            Page = page,
        };

        if (export)
        {
            var requests = await reports.ListRequestsAsync(query, EveryRow, cancellationToken);
            return await CsvAsync("Leave requests", FileDates(query.Period), requests.Items,
            [
                new(T("Employee"), row => row.Employee),
                new(T("Type"), row => row.LeaveType),
                new(T("First day"), row => row.StartDate),
                new(T("Last day"), row => row.EndDate),
                new(T("Days"), row => row.WorkingDays),
                new(T("Submitted"), row => row.RequestedOn),
                new(T("Decided by"), row => row.Decision?.Name),
                new(T("Decided on"), row => row.Decision?.Date),
                new(T("Status"), row => row.Status.ToText()),
            ], cancellationToken);
        }

        return View(new LeaveRequestsViewModel(
            await reports.ListRequestsAsync(query, cancellationToken: cancellationToken),
            await departments.ListOptionsAsync(cancellationToken),
            await leaveTypes.ListAsync(cancellationToken),
            query));
    }

    [HttpGet]
    public async Task<IActionResult> LeaveSummary(
        DateOnly? from, DateOnly? to, int? departmentId, LeaveReportGroup group, bool export, CancellationToken cancellationToken)
    {
        var period = ReportPeriod.Create(from, to, clock.Today);
        var rows = await reports.SummarizeAsync(period, departmentId, group, cancellationToken);

        if (export)
        {
            return await CsvAsync("Leave approvals summary", FileDates(period), rows,
            [
                new(group == LeaveReportGroup.Department ? T("Department") : T("Leave type"), row => row.Name),
                new(T("Requests"), row => row.Requests),
                new(T("Approved"), row => row.Approved),
                new(T("Rejected"), row => row.Rejected),
                new(T("Pending"), row => row.Pending),
                new(T("Cancelled"), row => row.Cancelled),
                new(T("Approval rate %"), row => row.ApprovalRate is { } rate ? Math.Round(rate * 100) : null),
                new(T("Days approved"), row => row.DaysApproved),
            ], cancellationToken);
        }

        return View(new LeaveSummaryViewModel(
            rows,
            await departments.ListOptionsAsync(cancellationToken),
            period,
            departmentId,
            group));
    }
}
