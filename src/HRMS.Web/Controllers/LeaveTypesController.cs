using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.LeaveManagement;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>Leave types: list, add, edit, delete (UC-23). HR Manager only.</summary>
[Authorize(Policy = Permissions.ManageLeavePolicies)]
public class LeaveTypesController(ILeaveTypeService leaveTypes, IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(await leaveTypes.ListAsync(cancellationToken));

    [HttpGet]
    public IActionResult Create() => View(new LeaveTypeFormViewModel());

    [HttpPost]
    public async Task<IActionResult> Create(LeaveTypeFormViewModel model)
    {
        if (!ModelState.IsValid || !await TryRunAsync(() => leaveTypes.CreateAsync(model.ToInput())))
        {
            return View(model);
        }

        return BackToList(UserMessages.LeaveTypeAdded);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken) =>
        await leaveTypes.FindAsync(id, cancellationToken) is { } type
            ? EditForm(type, LeaveTypeFormViewModel.From(type))
            : NotFound();

    [HttpPost]
    public async Task<IActionResult> Edit(int id, LeaveTypeFormViewModel model)
    {
        if (await leaveTypes.FindAsync(id, HttpContext.RequestAborted) is not { } type)
        {
            return NotFound();
        }

        var isFound = true;

        if (!ModelState.IsValid || !await TryRunAsync(async () =>
                isFound = await leaveTypes.UpdateAsync(id, model.ToInput(), model.IsActive, model.RowVersion)))
        {
            return EditForm(type, model);
        }

        return isFound ? BackToList(UserMessages.LeaveTypeSaved) : NotFound();
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken) =>
        await leaveTypes.FindAsync(id, cancellationToken) is { } type ? View(type) : NotFound();

    [HttpPost]
    [ActionName(nameof(Delete))]
    public async Task<IActionResult> ConfirmDelete(int id)
    {
        var isFound = true;

        if (!await TryRunAsync(async () => isFound = await leaveTypes.DeleteAsync(id)))
        {
            return await Delete(id, HttpContext.RequestAborted);
        }

        return isFound ? BackToList(UserMessages.LeaveTypeDeleted) : NotFound();
    }

    private ViewResult EditForm(LeaveTypeDetails type, LeaveTypeFormViewModel model)
    {
        ViewData["IsUsed"] = type.IsUsed;
        return View(nameof(Edit), model);
    }

    private RedirectToActionResult BackToList(string message)
    {
        TempData["Success"] = message;
        return RedirectToAction(nameof(Index));
    }
}
