using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.LeaveManagement;
using HRMS.Application.Organization;
using HRMS.Application.Reporting;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>The reports about leave (FR-07). They need their own permission: an HR Officer has only the other reports.</summary>
[Authorize(Policy = Permissions.ViewLeaveReports)]
[Route("Reports/[action]")]
public class LeaveReportsController(
    ILeaveReports reports,
    IDepartmentService departments,
    ILeaveTypeService leaveTypes,
    CompanyClock clock,
    IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    [HttpGet]
    public async Task<IActionResult> LeaveRequests(
        DateOnly? from,
        DateOnly? to,
        int? departmentId,
        int? leaveTypeId,
        LeaveReportStatus status,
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

        return View(new LeaveRequestsViewModel(
            await reports.ListRequestsAsync(query, cancellationToken),
            await departments.ListOptionsAsync(cancellationToken),
            await leaveTypes.ListAsync(cancellationToken),
            query));
    }

    [HttpGet]
    public async Task<IActionResult> LeaveSummary(
        DateOnly? from, DateOnly? to, int? departmentId, LeaveReportGroup group, CancellationToken cancellationToken)
    {
        var period = ReportPeriod.Create(from, to, clock.Today);

        return View(new LeaveSummaryViewModel(
            await reports.SummarizeAsync(period, departmentId, group, cancellationToken),
            await departments.ListOptionsAsync(cancellationToken),
            period,
            departmentId,
            group));
    }
}
