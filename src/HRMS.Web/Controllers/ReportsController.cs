using HRMS.Application.Audit.Contracts;
using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.Organization;
using HRMS.Application.Reporting;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

using static HRMS.Web.Localization.Texts;

namespace HRMS.Web.Controllers;

/// <summary>The reports (FR-07). Whose data they show is decided by ReportScope, the same as for the dashboard.</summary>
[Authorize(Policy = Permissions.ViewReports)]
public class ReportsController(
    IEmployeeReports reports,
    IAttendanceReport attendance,
    IDepartmentService departments,
    IPositionService positions,
    ICurrentUser currentUser,
    IAuditLogger auditLogger,
    CompanyClock clock,
    IExceptionTranslator exceptionTranslator)
    : ReportPageController(auditLogger, currentUser, exceptionTranslator)
{
    [HttpGet]
    public IActionResult Index()
    {
        ViewData["SeesEveryone"] = CurrentUser.HasPermission(Permissions.ViewAllEmployees);
        ViewData["SeesLeave"] = CurrentUser.HasPermission(Permissions.ViewLeaveReports);
        return View();
    }

    [HttpGet]
    public async Task<IActionResult> Directory(DirectoryQuery query, bool export, CancellationToken cancellationToken)
    {
        if (export)
        {
            var employees = await reports.ListDirectoryAsync(query, EveryRow, cancellationToken);
            return await CsvAsync("Employee directory", FileDate(clock.Today), employees.Items,
            [
                new(T("Number"), row => row.EmployeeNumber),
                new(T("Name"), row => row.Name),
                new(T("Department"), row => row.Department),
                new(T("Position"), row => row.Position),
                new(T("Manager"), row => row.Manager),
                new(T("Work email"), row => row.WorkEmail),
                new(T("Type"), row => row.Type.ToText()),
                new(T("Status"), row => row.Status.ToText()),
                new(T("On leave today"), row => row.IsOnLeave ? T("Yes") : T("No")),
            ], cancellationToken);
        }

        return View(new DirectoryViewModel(
            await reports.ListDirectoryAsync(query, cancellationToken: cancellationToken),
            await departments.ListOptionsAsync(cancellationToken),
            await positions.ListAsync(search: null, departmentId: null, isActive: null, cancellationToken),
            query));
    }

    [HttpGet]
    public async Task<IActionResult> ByPosition(int? departmentId, bool export, CancellationToken cancellationToken)
    {
        var headcounts = await reports.CountByPositionAsync(departmentId, cancellationToken);

        if (export)
        {
            return await CsvAsync("By department and position", FileDate(clock.Today), headcounts,
            [
                new(T("Department"), row => row.Department),
                new(T("Position"), row => row.Position),
                new(T("Active"), row => row.Active),
                new(T("Probation"), row => row.Probation),
                new(T("Total"), row => row.Total),
            ], cancellationToken);
        }

        return View(new ByPositionViewModel(headcounts, await departments.ListOptionsAsync(cancellationToken), departmentId));
    }

    [HttpGet]
    public async Task<IActionResult> NewHires(
        DateOnly? from,
        DateOnly? to,
        int? departmentId,
        bool export,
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

        if (export)
        {
            var employees = await reports.ListNewHiresAsync(query, EveryRow, cancellationToken);
            return await CsvAsync("New hires", FileDates(period), employees.Items,
            [
                new(T("Number"), row => row.EmployeeNumber),
                new(T("Name"), row => row.Name),
                new(T("Department"), row => row.Department),
                new(T("Position"), row => row.Position),
                new(T("Hire date"), row => row.HireDate),
                new(T("Status now"), row => row.Status.ToText()),
            ], cancellationToken);
        }

        return View(new NewHiresViewModel(
            await reports.ListNewHiresAsync(query, cancellationToken: cancellationToken),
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
        bool export,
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

        if (export)
        {
            var isOneDay = query.Period.IsOneDay;
            var report = await attendance.CreateAsync(query, EveryRow, cancellationToken);
            return await CsvAsync("Attendance summary", FileDates(query.Period), report.Employees.Items,
            [
                new(T("Number"), row => row.EmployeeNumber),
                new(T("Name"), row => row.Name),
                new(T("Department"), row => row.Department),
                new(T("Present"), row => row.Totals.DaysPresent),
                new(T("Late"), row => row.Totals.DaysLate),
                new(T("Absent"), row => row.Totals.DaysAbsent),
                new(T("On leave"), row => row.Totals.DaysOnLeave),
                new(T("Suspended"), row => row.Totals.DaysSuspended),
                new(T("No check-out"), row => row.Totals.MissingCheckOuts),
                isOneDay
                    ? new(T("Hours worked"), row => Hours(row.Totals.Worked))
                    : new(T("Hours missing"), row => row.IsPartTime ? null : Hours(row.Totals.Missing)),
            ], cancellationToken);
        }

        return View(new AttendanceReportViewModel(
            await attendance.CreateAsync(query, cancellationToken: cancellationToken),
            await departments.ListOptionsAsync(cancellationToken),
            query));
    }

    // Numbers, so that Excel can add them up.
    private static double Hours(TimeSpan time) => Math.Round(time.TotalHours, 2);
}
