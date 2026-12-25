using HRMS.Application.Notifications;

using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.ViewComponents;

/// <summary>The number next to Notifications in the menu. Shows nothing when everything has been read.</summary>
public sealed class UnreadCountViewComponent(IMyNotifications notifications) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync() =>
        View(await notifications.CountUnreadAsync(HttpContext.RequestAborted));
}
