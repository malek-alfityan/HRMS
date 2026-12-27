using HRMS.Application.Attendance;
using HRMS.Application.Common;
using HRMS.Application.Employees.Contracts;
using HRMS.Application.Identity;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.LeaveManagement;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>
/// What the user needs every day. Everything here belongs to the signed-in user: the id comes from the login
/// cookie, never from the address.
/// </summary>
public class HomeController(
    IEmployeeSummaries employeeSummaries,
    IMyAttendance attendance,
    IMyLeaveRequests leaveRequests,
    ILeaveApprovals approvals,
    IUserAccounts accounts,
    ICurrentUser currentUser,
    CompanyClock clock,
    IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    public const int LatestRequests = 5;

    [HttpGet]
    public Task<IActionResult> Index(CancellationToken cancellationToken) =>
        PageAsync(new LeaveRequestFormViewModel(), cancellationToken);

    [HttpPost]
    public Task<IActionResult> CheckIn() => RecordAsync(() => attendance.CheckInAsync(), UserMessages.CheckedIn);

    [HttpPost]
    public Task<IActionResult> CheckOut() => RecordAsync(() => attendance.CheckOutAsync(), UserMessages.CheckedOut);

    /// <summary>Submits the leave request form (UC-18).</summary>
    [HttpPost]
    [Authorize(Policy = Permissions.RequestLeave)]
    public async Task<IActionResult> RequestLeave(LeaveRequestFormViewModel model)
    {
        SubmittedLeave? submitted = null;

        if (!ModelState.IsValid || !await TryRunAsync(async () => submitted = await leaveRequests.SubmitAsync(model.ToInput())))
        {
            return await PageAsync(model, HttpContext.RequestAborted);
        }

        if (submitted is null)
        {
            return NotFound();
        }

        TempData["Success"] =
            $"Your leave request for {submitted.WorkingDays} working {(submitted.WorkingDays == 1 ? "day" : "days")} has been submitted.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> PageAsync(LeaveRequestFormViewModel form, CancellationToken cancellationToken)
    {
        var profile = await employeeSummaries.FindByUserIdAsync(currentUser.UserId!, cancellationToken);

        return View(nameof(Index), new HomeViewModel(
            clock.Today,
            profile?.FirstName,
            currentUser.HasPermission(Permissions.ApproveLeave) ? await approvals.ListWaitingAsync(cancellationToken) : [],
            await attendance.FindTodayAsync(cancellationToken),
            profile is not null && currentUser.HasPermission(Permissions.RequestLeave)
                ? new HomeLeaveViewModel(
                    form,
                    await leaveRequests.ListChoicesAsync(cancellationToken: cancellationToken),
                    (await leaveRequests.ListAsync(pageSize: LatestRequests, cancellationToken: cancellationToken)).Items)
                : null,
            currentUser.HasPermission(Permissions.ManageUsers) ? await accounts.CountAsync(cancellationToken) : null));
    }

    // The request is not cancelled when the user closes the page: a click on the button counts.
    private async Task<IActionResult> RecordAsync(Func<Task<bool>> record, string message)
    {
        var isEmployee = true;

        if (!await TryRunAsync(async () => isEmployee = await record()))
        {
            return await Index(HttpContext.RequestAborted);
        }

        if (!isEmployee)
        {
            return NotFound();
        }

        TempData["Success"] = message;
        return RedirectToAction(nameof(Index));
    }
}
