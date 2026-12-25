using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.LeaveManagement;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>
/// Leave requests that wait for this user, and their past decisions (UC-20, UC-21). The permission opens the page;
/// which requests appear is decided by ILeaveApprovals, and any other request answers 404.
/// </summary>
[Authorize(Policy = Permissions.ApproveLeave)]
public class LeaveApprovalsController(ILeaveApprovals approvals, IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    [HttpGet]
    public async Task<IActionResult> Index(int page = 1, CancellationToken cancellationToken = default) =>
        View(new LeaveApprovalListViewModel(
            await approvals.ListWaitingAsync(cancellationToken), await approvals.ListDecidedAsync(page, cancellationToken)));

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken) =>
        await PageAsync(id, new LeaveDecisionFormViewModel(), cancellationToken);

    [HttpPost]
    public Task<IActionResult> Approve(int id, LeaveDecisionFormViewModel model) =>
        DecideAsync(id, model, () => approvals.ApproveAsync(id, model.Comment, model.RowVersion), UserMessages.LeaveApproved);

    [HttpPost]
    public Task<IActionResult> Reject(int id, LeaveDecisionFormViewModel model) =>
        DecideAsync(id, model, () => approvals.RejectAsync(id, model.Comment, model.RowVersion), UserMessages.LeaveRejected);

    private async Task<IActionResult> DecideAsync(
        int id, LeaveDecisionFormViewModel model, Func<Task<bool>> decide, string message)
    {
        var isFound = true;

        if (!ModelState.IsValid || !await TryRunAsync(async () => isFound = await decide()))
        {
            return await PageAsync(id, model, HttpContext.RequestAborted);
        }

        if (!isFound)
        {
            return NotFound();
        }

        TempData["Success"] = message;
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> PageAsync(int id, LeaveDecisionFormViewModel form, CancellationToken cancellationToken)
    {
        if (await approvals.FindAsync(id, cancellationToken) is not { } details)
        {
            return NotFound();
        }

        ViewData["Form"] = form;
        return View(nameof(Details), details);
    }
}
