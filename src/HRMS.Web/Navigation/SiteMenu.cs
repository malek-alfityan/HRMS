using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;

using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Navigation;

/// <param name="Permissions">The user needs at least one of these.</param>
public sealed record MenuItem(string Group, string Title, string Controller, params string[] Permissions);

public sealed record MenuLink(MenuItem Item, string Address);

/// <summary>
/// The sections of the site, in one place for the side menu.
/// Hiding a link is only for convenience: each page checks the permission itself.
/// </summary>
public static class SiteMenu
{
    private static readonly MenuItem[] Items =
    [
        new("Reports", "Dashboard", "Dashboard",
            Permissions.ViewReports),
        new("Reports", "Reports", "Reports",
            Permissions.ViewReports),
        new("Reports", "Audit log", "AuditLog",
            Permissions.ViewAuditLog),
        new("People", "Employees", "Employees",
            Permissions.ViewAllEmployees, Permissions.ViewDirectReports),
        new("Organization", "Departments", "Departments",
            Permissions.ManageOrganization),
        new("Organization", "Positions", "Positions",
            Permissions.ManageOrganization),
        new("Attendance and leave", "Attendance", "Attendance",
            Permissions.ViewEmployees),
        new("Attendance and leave", "Leave approvals", "LeaveApprovals",
            Permissions.ApproveLeave),
        new("Attendance and leave", "Leave balances", "LeaveBalances",
            Permissions.ManageLeavePolicies),
        new("Attendance and leave", "Leave types", "LeaveTypes",
            Permissions.ManageLeavePolicies),
        new("Attendance and leave", "Public holidays", "PublicHolidays",
            Permissions.ManageLeavePolicies),
        new("Administration", "User accounts", "Users",
            Permissions.ManageUsers),
        new("Administration", "Work settings", "WorkSettings",
            Permissions.ManageWorkSettings),
    ];

    public static IEnumerable<MenuItem> ItemsFor(ICurrentUser user) =>
        Items.Where(item => item.Permissions.Any(user.HasPermission));

    public static IReadOnlyList<MenuLink> LinksFor(ICurrentUser user, IUrlHelper url) =>
        [.. ItemsFor(user)
            .Select(item => new MenuLink(item, url.Action("Index", item.Controller)!))];
}
