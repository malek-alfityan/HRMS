using HRMS.Application.Common;
using HRMS.Application.Notifications;

using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>The notifications of the signed-in user. Open to every role, because everyone sees only their own.</summary>
public class NotificationsController(IMyNotifications notifications) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(int page = 1, CancellationToken cancellationToken = default) =>
        View(await notifications.ListAsync(page, cancellationToken));

    [HttpPost]
    public async Task<IActionResult> MarkAsRead(int id, int page = 1) =>
        await notifications.MarkAsReadAsync(id) ? RedirectToAction(nameof(Index), page == 1 ? null : new { page }) : NotFound();

    [HttpPost]
    public async Task<IActionResult> MarkAllAsRead()
    {
        await notifications.MarkAllAsReadAsync();
        TempData["Success"] = UserMessages.NotificationsRead;
        return RedirectToAction(nameof(Index));
    }
}
