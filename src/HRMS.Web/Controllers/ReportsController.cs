using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.Organization;
using HRMS.Application.Reporting;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>The reports (FR-07). Whose data they show is decided by ReportScope, the same as for the dashboard.</summary>
[Authorize(Policy = Permissions.ViewReports)]
public class ReportsController(
    IEmployeeReports reports,
    IAttendanceReport attendance,
    IDepartmentService departments,
    IPositionService positions,
    ICurrentUser currentUser,
    CompanyClock clock,
    IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    [HttpGet]
    public IActionResult Index()
    {
        ViewData["SeesEveryone"] = currentUser.HasPermission(Permissions.ViewAllEmployees);
        ViewData["SeesLeave"] = currentUser.HasPermission(Permissions.ViewLeaveReports);
        return View();
    }

    [HttpGet]
    public async Task<IActionResult> Directory(DirectoryQuery query, CancellationToken cancellationToken) =>
        View(new DirectoryViewModel(
            await reports.ListDirectoryAsync(query, cancellationToken),
            await departments.ListOptionsAsync(cancellationToken),
            await positions.ListAsync(search: null, departmentId: null, isActive: null, cancellationToken),
            query));

    [HttpGet]
    public async Task<IActionResult> ByPosition(int? departmentId, CancellationToken cancellationToken) =>
        View(new ByPositionViewModel(
            await reports.CountByPositionAsync(departmentId, cancellationToken),
            await departments.ListOptionsAsync(cancellationToken),
            departmentId));

    [HttpGet]
    public async Task<IActionResult> NewHires(
        DateOnly? from,
        DateOnly? to,
        int? departmentId,
        CancellationToken cancellationToken,
        EmployeeReportSort sort = EmployeeReportSort.HireDate,
        bool descending = true,
        int page = 1)
    {
        var period = ReportPeriod.Create(from, to, clock.Today);
        var query = new NewHiresQuery
        {
            From = period.From,
            To = period.To,
            DepartmentId = departmentId,
            Sort = sort,
            Descending = descending,
            Page = page,
        };

        return View(new NewHiresViewModel(
            await reports.ListNewHiresAsync(query, cancellationToken),
            await departments.ListOptionsAsync(cancellationToken),
            query));
    }

    [HttpGet]
    public async Task<IActionResult> Attendance(
        DateOnly? from,
        DateOnly? to,
        int? departmentId,
        AttendanceReportSort sort,
        bool descending,
        CancellationToken cancellationToken,
        int page = 1)
    {
        var query = new AttendanceReportQuery
        {
            Period = ReportPeriod.Create(from, to, clock.Today),
            DepartmentId = departmentId,
            Sort = sort,
            Descending = descending,
            Page = page,
        };

        return View(new AttendanceReportViewModel(
            await attendance.CreateAsync(query, cancellationToken),
            await departments.ListOptionsAsync(cancellationToken),
            query));
    }
}
