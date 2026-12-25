using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.LeaveManagement;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>
/// The signed-in employee's own leave requests: list, details, edit, cancel (UC-19). The form for a new one is on the home page.
/// The request of someone else answers 404.
/// </summary>
[Authorize(Policy = Permissions.RequestLeave)]
public class LeaveRequestsController(IMyLeaveRequests requests, IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    [HttpGet]
    public async Task<IActionResult> Index(int page = 1, CancellationToken cancellationToken = default) =>
        View(await requests.ListAsync(page, cancellationToken: cancellationToken));

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken) =>
        await requests.FindAsync(id, cancellationToken) is { } details ? View(details) : NotFound();

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        if (await requests.FindAsync(id, cancellationToken) is not { } details)
        {
            return NotFound();
        }

        return details.CanChange
            ? await EditFormAsync(id, LeaveRequestFormViewModel.From(details))
            : RedirectToAction(nameof(Details), new { id }); // It was answered; the page shows it.
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, LeaveRequestFormViewModel model)
    {
        if (await requests.FindAsync(id, HttpContext.RequestAborted) is null)
        {
            return NotFound();
        }

        var isFound = true;

        if (!ModelState.IsValid || !await TryRunAsync(async () =>
                isFound = await requests.UpdateAsync(id, model.ToInput(), model.RowVersion)))
        {
            return await EditFormAsync(id, model);
        }

        return isFound ? ToDetails(id, UserMessages.LeaveRequestSaved) : NotFound();
    }

    [HttpGet]
    public async Task<IActionResult> Cancel(int id, CancellationToken cancellationToken)
    {
        if (await requests.FindAsync(id, cancellationToken) is not { } details)
        {
            return NotFound();
        }

        return details.CanChange ? View(details) : RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Cancel(int id, byte[] rowVersion)
    {
        var isFound = true;

        if (!await TryRunAsync(async () => isFound = await requests.CancelAsync(id, rowVersion)))
        {
            return await requests.FindAsync(id, HttpContext.RequestAborted) is { } details ? View(details) : NotFound();
        }

        return isFound ? ToDetails(id, UserMessages.LeaveRequestCancelled) : NotFound();
    }

    private async Task<IActionResult> EditFormAsync(int id, LeaveRequestFormViewModel model)
    {
        ViewData["Choices"] = await requests.ListChoicesAsync(id, HttpContext.RequestAborted);
        return View(nameof(Edit), model);
    }

    private RedirectToActionResult ToDetails(int id, string message)
    {
        TempData["Success"] = message;
        return RedirectToAction(nameof(Details), new { id });
    }
}
