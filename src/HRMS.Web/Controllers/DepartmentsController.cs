using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.Organization;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>Departments: list, add, edit, delete (FR-03).</summary>
[Authorize(Policy = Permissions.ManageOrganization)]
public class DepartmentsController(IDepartmentService departments, IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    [HttpGet]
    public async Task<IActionResult> Index(string? search, bool? isActive, CancellationToken cancellationToken) =>
        View(new DepartmentListViewModel(
            await departments.ListAsync(search, isActive, cancellationToken), search, isActive));

    [HttpGet]
    public IActionResult Create() => View(new DepartmentFormViewModel());

    [HttpPost]
    public async Task<IActionResult> Create(DepartmentFormViewModel model)
    {
        if (!ModelState.IsValid || !await TryRunAsync(() => departments.CreateAsync(model.ToInput())))
        {
            return View(model);
        }

        return BackToList(UserMessages.DepartmentAdded);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken) =>
        await departments.FindAsync(id, cancellationToken) is { } department
            ? await EditFormAsync(id, DepartmentFormViewModel.From(department))
            : NotFound();

    [HttpPost]
    public async Task<IActionResult> Edit(int id, DepartmentFormViewModel model)
    {
        var isFound = true;

        if (!ModelState.IsValid || !await TryRunAsync(async () =>
                isFound = await departments.UpdateAsync(id, model.ToInput(), model.ManagerEmployeeId, model.IsActive)))
        {
            return await EditFormAsync(id, model);
        }

        return isFound ? BackToList(UserMessages.DepartmentSaved) : NotFound();
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken) =>
        await departments.FindAsync(id, cancellationToken) is { } department ? View(department) : NotFound();

    [HttpPost]
    [ActionName(nameof(Delete))]
    public async Task<IActionResult> ConfirmDelete(int id)
    {
        var isFound = true;

        if (!await TryRunAsync(async () => isFound = await departments.DeleteAsync(id)))
        {
            return await Delete(id, HttpContext.RequestAborted);
        }

        return isFound ? BackToList(UserMessages.DepartmentDeleted) : NotFound();
    }

    private async Task<IActionResult> EditFormAsync(int id, DepartmentFormViewModel model)
    {
        ViewData["Managers"] = await departments.ListManagerOptionsAsync(id, HttpContext.RequestAborted);
        return View(nameof(Edit), model);
    }

    private RedirectToActionResult BackToList(string message)
    {
        TempData["Success"] = message;
        return RedirectToAction(nameof(Index));
    }
}
