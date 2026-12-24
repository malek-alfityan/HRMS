using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Application.Identity.Contracts;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>Deleting a record that was added by mistake, and restoring it. HR Manager only.</summary>
[Authorize(Policy = Permissions.DeleteEmployees)]
[Route("Employees/[action]")]
public class EmployeeDeletionController(IEmployeeDeletion deletion, IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        if (await deletion.FindCandidateAsync(id, HttpContext.RequestAborted) is not { } candidate)
        {
            return NotFound();
        }

        return candidate.IsInTime ? View(candidate) : RedirectToAction("Details", "Employees", new { id });
    }

    [HttpPost("{id:int}")]
    public async Task<IActionResult> Delete(int id, byte[] rowVersion)
    {
        if (await deletion.FindCandidateAsync(id, HttpContext.RequestAborted) is not { } candidate)
        {
            return NotFound();
        }

        if (!await TryRunAsync(() => deletion.DeleteAsync(id, rowVersion)))
        {
            // Keep the version the page was opened with, so a second click does not skip the conflict message.
            return View(candidate with { RowVersion = rowVersion });
        }

        TempData["Success"] = UserMessages.EmployeeDeleted;
        return RedirectToAction("Index", "Employees");
    }

    [HttpGet]
    public Task<IActionResult> Deleted() => DeletedListAsync();

    [HttpPost("{id:int}")]
    public async Task<IActionResult> Restore(int id, byte[] rowVersion)
    {
        var result = RestoreResult.NotFound;

        if (!await TryRunAsync(async () => result = await deletion.RestoreAsync(id, rowVersion)))
        {
            return await DeletedListAsync();
        }

        if (result == RestoreResult.NotFound)
        {
            return NotFound();
        }

        TempData["Success"] = result == RestoreResult.RestoredWithoutManager
            ? UserMessages.EmployeeRestoredWithoutManager
            : UserMessages.EmployeeRestored;
        return RedirectToAction("Details", "Employees", new { id });
    }

    private async Task<IActionResult> DeletedListAsync() =>
        View("Deleted", await deletion.ListDeletedAsync(HttpContext.RequestAborted));
}
