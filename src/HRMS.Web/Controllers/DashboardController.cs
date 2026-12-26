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
    ICurrentUser currentUser,
    CompanyClock clock,
    IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    /// <summary>Without dates, the period is this month until today.</summary>
    [HttpGet]
    public async Task<IActionResult> Index(DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        var last = to ?? clock.Today;
        var first = from ?? new DateOnly(last.Year, last.Month, 1);
        (first, last) = first <= last ? (first, last) : (last, first);

        return View(new DashboardViewModel(
            await dashboard.CountEmployeesAsync(cancellationToken),
            await dashboard.CountPendingLeaveAsync(cancellationToken),
            await dashboard.CountNewHiresAsync(first, last, cancellationToken),
            await dashboard.CountAttendanceAsync(first, last, cancellationToken),
            first,
            last,
            currentUser.HasPermission(Permissions.ViewAllEmployees)));
    }
}
