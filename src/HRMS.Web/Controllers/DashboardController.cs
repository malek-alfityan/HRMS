using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.Reporting;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>The main numbers of the company, or of the team for a department manager (FR-07).</summary>
[Authorize(Policy = Permissions.ViewReports)]
public class DashboardController(
    IDashboard dashboard,
    IAuditLogReader auditLog,
    ICurrentUser currentUser,
    CompanyClock clock,
    IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    /// <summary>Without dates, the period is this month until today.</summary>
    [HttpGet]
    public async Task<IActionResult> Index(DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        var period = ReportPeriod.Create(from, to, clock.Today);

        return View(new DashboardViewModel(
            await dashboard.CountEmployeesAsync(cancellationToken),
            await dashboard.CountPendingLeaveAsync(cancellationToken),
            await dashboard.CountNewHiresAsync(period.From, period.To, cancellationToken),
            await dashboard.CountAttendanceAsync(period.From, period.To, cancellationToken),
            period,
            currentUser.HasPermission(Permissions.ViewAllEmployees),
            currentUser.HasPermission(Permissions.ViewAuditLog)
                ? await auditLog.ListRecentHrActivityAsync(cancellationToken)
                : null));
    }
}
