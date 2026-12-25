using HRMS.Application.Notifications;

using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.ViewComponents;

/// <summary>The bell at the top of every page: how many notifications are unread, and the latest ones.</summary>
public sealed class NotificationBellViewComponent(IMyNotifications notifications) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync() =>
        View(await notifications.GetOverviewAsync(HttpContext.RequestAborted));
}
