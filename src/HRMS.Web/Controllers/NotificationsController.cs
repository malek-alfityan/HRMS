using HRMS.Application.Notifications;
using HRMS.Domain.Attendance;

using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>The notifications of the signed-in user. Open to every role, because everyone sees only their own.</summary>
public class NotificationsController(IMyNotifications notifications) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(int page = 1, CancellationToken cancellationToken = default) =>
        View(await notifications.ListAsync(page, cancellationToken));

    /// <summary>Marks the notification as read and goes to the record it is about.</summary>
    [HttpPost]
    public async Task<IActionResult> Open(int id) => await notifications.OpenAsync(id) switch
    {
        null => NotFound(),
        { Entity: nameof(AttendanceSession), Id: { } sessionId } =>
            RedirectToAction(nameof(AttendanceController.Details), "Attendance", new { id = sessionId }),
        _ => RedirectToAction(nameof(Index)),
    };

    [HttpPost]
    public async Task<IActionResult> MarkAsRead(int id, int page = 1) =>
        await notifications.OpenAsync(id) is null
            ? NotFound()
            : RedirectToAction(nameof(Index), page == 1 ? null : new { page });
}
