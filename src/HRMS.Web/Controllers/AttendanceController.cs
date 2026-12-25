using HRMS.Application.Attendance;
using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.Organization;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>
/// Attendance records and their correction (UC-16, UC-17). Whoever may see an employee may see their attendance,
/// so the pages ask for the same permission. Who may correct whom depends on the record: see IAttendanceCorrections.
/// </summary>
[Authorize(Policy = Permissions.ViewEmployees)]
public class AttendanceController(
    IAttendanceRecords records,
    IAttendanceCorrections corrections,
    IDepartmentService departments,
    ICurrentUser currentUser,
    CompanyClock clock,
    IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    [HttpGet]
    public async Task<IActionResult> Index(AttendanceQuery query, CancellationToken cancellationToken)
    {
        var isFiltered = query != new AttendanceQuery { Page = query.Page };
        var to = query.To ?? clock.Today;
        var from = query.From ?? to.AddDays(1 - IAttendanceRecords.DefaultDays);
        query = query with { From = from < to ? from : to, To = from < to ? to : from };

        return View(new AttendanceListViewModel(
            await records.ListAsync(query, cancellationToken),
            await departments.ListOptionsAsync(cancellationToken),
            query,
            SeesOthers: currentUser.HasPermission(Permissions.ViewAllEmployees)
                || currentUser.HasPermission(Permissions.ViewDirectReports),
            CanAdd: (await corrections.ListEmployeesAsync(cancellationToken)).Count > 0,
            isFiltered));
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken) =>
        await records.FindAsync(id, cancellationToken) is { } details ? View(details) : NotFound();

    [HttpGet]
    public async Task<IActionResult> Correct(int id, CancellationToken cancellationToken)
    {
        if (await records.FindAsync(id, cancellationToken) is not { } details)
        {
            return NotFound();
        }

        return details.CanCorrect
            ? CorrectForm(details, new CorrectionViewModel
            {
                CheckIn = TimeOnly.FromDateTime(details.Record.CheckIn),
                CheckOut = details.Record.CheckOut is { } checkOut ? TimeOnly.FromDateTime(checkOut) : null,
                RowVersion = details.RowVersion,
            })
            : Forbid();
    }

    [HttpPost]
    public async Task<IActionResult> Correct(int id, CorrectionViewModel model)
    {
        if (await records.FindAsync(id, HttpContext.RequestAborted) is not { } details)
        {
            return NotFound();
        }

        if (!details.CanCorrect)
        {
            return Forbid();
        }

        var isFound = true;

        if (!ModelState.IsValid || !await TryRunAsync(async () =>
                isFound = await corrections.CorrectAsync(id, model.ToInput(), model.RowVersion)))
        {
            return CorrectForm(details, model);
        }

        return isFound ? ToDetails(id, UserMessages.AttendanceCorrected) : NotFound();
    }

    [HttpGet]
    public Task<IActionResult> Create() => CreateFormAsync(new AttendanceAddViewModel());

    [HttpPost]
    public async Task<IActionResult> Create(AttendanceAddViewModel model)
    {
        var id = 0;

        if (!ModelState.IsValid || !await TryRunAsync(async () =>
                id = await corrections.AddAsync(model.EmployeeId!.Value, model.WorkDate!.Value, model.ToInput())))
        {
            return await CreateFormAsync(model);
        }

        return ToDetails(id, UserMessages.AttendanceAdded);
    }

    private ViewResult CorrectForm(AttendanceDetails details, CorrectionViewModel model)
    {
        ViewData["Record"] = details.Record;
        return View(nameof(Correct), model);
    }

    private async Task<IActionResult> CreateFormAsync(AttendanceAddViewModel model)
    {
        var employees = await corrections.ListEmployeesAsync(HttpContext.RequestAborted);
        if (employees.Count == 0)
        {
            return Forbid();
        }

        ViewData["Employees"] = employees;
        return View(nameof(Create), model);
    }

    private RedirectToActionResult ToDetails(int id, string message)
    {
        TempData["Success"] = message;
        return RedirectToAction(nameof(Details), new { id });
    }
}
