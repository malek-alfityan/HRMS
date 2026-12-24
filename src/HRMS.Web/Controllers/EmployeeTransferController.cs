using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.Organization;
using HRMS.Web.Models;
using HRMS.Web.Services;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>Transfer, promotion and change of manager (UC-10).</summary>
[Authorize(Policy = Permissions.EditEmployees)]
[Route("Employees/Transfer/{id:int}")]
public class EmployeeTransferController(
    IEmployeeAssignments assignments,
    IDepartmentService departments,
    AssignmentOptions assignmentOptions,
    CompanyClock clock,
    IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    [HttpGet]
    public async Task<IActionResult> Index(int id) =>
        await assignments.FindCurrentAsync(id, HttpContext.RequestAborted) is { } current
            ? await FormAsync(id, current, TransferViewModel.From(current, clock.Today))
            : NotFound();

    [HttpPost]
    public async Task<IActionResult> Index(int id, TransferViewModel model)
    {
        if (await assignments.FindCurrentAsync(id, HttpContext.RequestAborted) is not { } current)
        {
            return NotFound();
        }

        if (!ModelState.IsValid
            || !await TryRunAsync(() => assignments.ChangeAsync(id, model.ToChange(), model.RowVersion)))
        {
            return await FormAsync(id, current, model);
        }

        TempData["Success"] = UserMessages.AssignmentChanged;
        return RedirectToAction("Details", "Employees", new { id });
    }

    private async Task<IActionResult> FormAsync(int id, CurrentAssignment current, TransferViewModel model)
    {
        var cancellationToken = HttpContext.RequestAborted;
        var departmentOptions = await departments.ListOptionsAsync(cancellationToken);

        ViewData["Current"] = current;
        ViewData["Departments"] = departmentOptions.Where(d => d.IsActive || d.Id == current.DepartmentId).ToList();
        ViewData["Assignment"] = await LoadOptionsAsync(id, current, model.DepartmentId ?? current.DepartmentId, cancellationToken);
        if (current.DirectReportCount > 0)
        {
            ViewData["ReportsManagers"] = await assignments.ListReportsManagerOptionsAsync(id, cancellationToken);
        }

        return View(model);
    }

    private async Task<AssignmentOptionsViewModel> LoadOptionsAsync(
        int id, CurrentAssignment current, int departmentId, CancellationToken cancellationToken)
    {
        var options = await assignmentOptions.LoadAsync(departmentId, exceptEmployeeId: id, cancellationToken);

        // Someone can hold a position that became inactive; without it here, the form would silently drop it.
        return departmentId != current.DepartmentId || options.Positions.Any(p => p.Id == current.PositionId)
            ? options
            : options with { Positions = [new SelectOption(current.PositionId, current.Position), .. options.Positions] };
    }
}
