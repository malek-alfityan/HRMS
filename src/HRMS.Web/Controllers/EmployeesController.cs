using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.Organization;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>The employee list and profiles, and adding and editing employees (FR-02).</summary>
[Authorize(Policy = Permissions.ViewEmployees)]
public class EmployeesController(
    IEmployeeDirectory directory,
    IEmployeeService employees,
    IEmployeePhotos photos,
    IDepartmentService departments,
    IPositionService positions,
    ICurrentUser currentUser,
    IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    [HttpGet]
    public async Task<IActionResult> Index(EmployeeQuery query, CancellationToken cancellationToken)
    {
        // An employee who may see only themselves has My profile instead of a list.
        if (!currentUser.HasPermission(Permissions.ViewAllEmployees)
            && !currentUser.HasPermission(Permissions.ViewDirectReports))
        {
            return Forbid();
        }

        return View(new EmployeeListViewModel(
            await directory.ListAsync(query, cancellationToken),
            await departments.ListOptionsAsync(cancellationToken),
            query));
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken) =>
        await directory.FindAsync(id, cancellationToken) is { } profile ? View(profile) : NotFound();

    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Photo(int id, CancellationToken cancellationToken)
    {
        if (await photos.OpenAsync(id, cancellationToken) is not { } photo)
        {
            return NotFound();
        }

        // The browser must treat the file as the image type we checked, and never guess another one.
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(photo.Content, photo.ContentType);
    }

    [HttpGet]
    [Authorize(Policy = Permissions.EditEmployees)]
    public Task<IActionResult> Create() => CreateFormAsync(new EmployeeAddViewModel());

    [HttpPost]
    [Authorize(Policy = Permissions.EditEmployees)]
    public async Task<IActionResult> Create(EmployeeAddViewModel model)
    {
        var id = 0;

        if (!ModelState.IsValid || !await TryRunAsync(async () =>
                id = await employees.CreateAsync(model.ToDetails(), model.ToStart(), ToUpload(model.Photo))))
        {
            return await CreateFormAsync(model);
        }

        TempData["Success"] = UserMessages.EmployeeAdded;
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet]
    [Authorize(Policy = Permissions.EditEmployees)]
    public async Task<IActionResult> Edit(int id) =>
        await employees.FindForEditAsync(id, HttpContext.RequestAborted) is { } employee
            ? EditForm(employee, EmployeeEditViewModel.From(employee))
            : NotFound();

    [HttpPost]
    [Authorize(Policy = Permissions.EditEmployees)]
    public async Task<IActionResult> Edit(int id, EmployeeEditViewModel model)
    {
        if (await employees.FindForEditAsync(id, HttpContext.RequestAborted) is not { } employee)
        {
            return NotFound();
        }

        if (!ModelState.IsValid || !await TryRunAsync(() => employees.UpdateAsync(
                id, model.ToDetails(), ToUpload(model.Photo), model.RemovePhoto, model.RowVersion)))
        {
            return EditForm(employee, model);
        }

        TempData["Success"] = UserMessages.EmployeeSaved;
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>What the form can offer after the user chooses a department (see assignment.js).</summary>
    [HttpGet]
    [Authorize(Policy = Permissions.EditEmployees)]
    public async Task<IActionResult> AssignmentOptions(int departmentId, CancellationToken cancellationToken) =>
        Json(await LoadAssignmentOptionsAsync(departmentId, cancellationToken));

    private async Task<IActionResult> CreateFormAsync(EmployeeAddViewModel model)
    {
        var options = await departments.ListOptionsAsync(HttpContext.RequestAborted);
        ViewData["Departments"] = options.Where(d => d.IsActive).ToList();
        ViewData["Assignment"] = model.DepartmentId is { } departmentId
            ? await LoadAssignmentOptionsAsync(departmentId, HttpContext.RequestAborted)
            : AssignmentOptionsViewModel.Empty;
        AskForPhotoAgain(model);
        return View(model);
    }

    private ViewResult EditForm(EmployeeForEdit employee, EmployeeEditViewModel model)
    {
        ViewData["Employee"] = employee;
        AskForPhotoAgain(model);
        return View(model);
    }

    private async Task<AssignmentOptionsViewModel> LoadAssignmentOptionsAsync(int departmentId, CancellationToken cancellationToken)
    {
        var positionOptions = await positions.ListOptionsAsync(departmentId, cancellationToken);
        var managerOptions = await departments.ListManagerOptionsAsync(departmentId, cancellationToken);
        return new AssignmentOptionsViewModel(
            [.. positionOptions.Select(p => new SelectOption(p.Id, p.Title))],
            [.. managerOptions.Select(m => new SelectOption(m.EmployeeId, $"{m.Name}, {m.EmployeeNumber}"))]);
    }

    // A browser never sends a chosen file back to the page, so after an error the user has to choose it again.
    private void AskForPhotoAgain(EmployeeFormViewModel model)
    {
        if (model.Photo is not null && ModelState[nameof(model.Photo)] is not { Errors.Count: > 0 })
        {
            ModelState.AddModelError(nameof(model.Photo), "Please choose the photo again.");
        }
    }

    private static PhotoUpload? ToUpload(IFormFile? file) => file is null ? null : new PhotoUpload(file.OpenReadStream());
}
