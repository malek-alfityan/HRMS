using HRMS.Application.Attendance;
using HRMS.Application.Common;
using HRMS.Application.Employees.Contracts;
using HRMS.Application.Identity;
using HRMS.Application.Identity.Contracts;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>
/// What the user needs every day. Everything here belongs to the signed-in user: the id comes from the login
/// cookie, never from the address.
/// </summary>
public class HomeController(
    IEmployeeSummaries employeeSummaries,
    IMyAttendance attendance,
    IUserAccounts accounts,
    ICurrentUser currentUser,
    CompanyClock clock,
    IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var profile = await employeeSummaries.FindByUserIdAsync(currentUser.UserId!, cancellationToken);

        return View(nameof(Index), new HomeViewModel(
            clock.Today,
            profile?.FirstName,
            await attendance.FindTodayAsync(cancellationToken),
            currentUser.HasPermission(Permissions.ManageUsers) ? await accounts.CountAsync(cancellationToken) : null));
    }

    [HttpPost]
    public Task<IActionResult> CheckIn() => RecordAsync(() => attendance.CheckInAsync(), UserMessages.CheckedIn);

    [HttpPost]
    public Task<IActionResult> CheckOut() => RecordAsync(() => attendance.CheckOutAsync(), UserMessages.CheckedOut);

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
