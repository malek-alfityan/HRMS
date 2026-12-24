using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.Organization;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>Job positions: list, add, edit, delete (FR-04).</summary>
[Authorize(Policy = Permissions.ManageOrganization)]
public class PositionsController(
    IPositionService positions, IDepartmentService departments, IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    [HttpGet]
    public async Task<IActionResult> Index(
        string? search, int? departmentId, bool? isActive, CancellationToken cancellationToken) =>
        View(new PositionListViewModel(
            await positions.ListAsync(search, departmentId, isActive, cancellationToken),
            await departments.ListOptionsAsync(cancellationToken),
            search,
            departmentId,
            isActive));

    [HttpGet]
    public Task<IActionResult> Create() => FormAsync(nameof(Create), new PositionFormViewModel());

    [HttpPost]
    public async Task<IActionResult> Create(PositionFormViewModel model)
    {
        if (!ModelState.IsValid || !await TryRunAsync(() => positions.CreateAsync(model.ToInput())))
        {
            return await FormAsync(nameof(Create), model);
        }

        return BackToList(UserMessages.PositionAdded);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken) =>
        await positions.FindAsync(id, cancellationToken) is { } position
            ? await FormAsync(nameof(Edit), PositionFormViewModel.From(position))
            : NotFound();

    [HttpPost]
    public async Task<IActionResult> Edit(int id, PositionFormViewModel model)
    {
        var isFound = true;

        if (!ModelState.IsValid || !await TryRunAsync(async () =>
                isFound = await positions.UpdateAsync(id, model.ToInput(), model.IsActive)))
        {
            return await FormAsync(nameof(Edit), model);
        }

        return isFound ? BackToList(UserMessages.PositionSaved) : NotFound();
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken) =>
        await positions.FindAsync(id, cancellationToken) is { } position ? View(position) : NotFound();

    [HttpPost]
    [ActionName(nameof(Delete))]
    public async Task<IActionResult> ConfirmDelete(int id)
    {
        var isFound = true;

        if (!await TryRunAsync(async () => isFound = await positions.DeleteAsync(id)))
        {
            return await Delete(id, HttpContext.RequestAborted);
        }

        return isFound ? BackToList(UserMessages.PositionDeleted) : NotFound();
    }

    private async Task<IActionResult> FormAsync(string view, PositionFormViewModel model)
    {
        // An inactive department is offered only when the position already belongs to it.
        var options = await departments.ListOptionsAsync(HttpContext.RequestAborted);
        ViewData["Departments"] = options.Where(d => d.IsActive || d.Id == model.DepartmentId).ToList();
        return View(view, model);
    }

    private RedirectToActionResult BackToList(string message)
    {
        TempData["Success"] = message;
        return RedirectToAction(nameof(Index));
    }
}
