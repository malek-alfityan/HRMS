using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;

using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Navigation;

/// <param name="Permissions">The user needs at least one of these.</param>
public sealed record MenuItem(string Group, string Title, string Description, string Controller, params string[] Permissions)
{
    /// <summary>False while the page is still being built, so the menu never leads to an error page.</summary>
    public bool IsReady { get; init; } = true;
}

public sealed record MenuLink(MenuItem Item, string Address);

/// <summary>
/// The sections of the site, in one place for the side menu and the home page.
/// Hiding a link is only for convenience: each page checks the permission itself.
/// </summary>
public static class SiteMenu
{
    private static readonly MenuItem[] Items =
    [
        new("People", "Employees", "Search and view employee records", "Employees",
            Permissions.ViewAllEmployees, Permissions.ViewDirectReports) { IsReady = false },
        new("Organization", "Departments", "Manage departments and their managers", "Departments",
            Permissions.ManageOrganization) { IsReady = false },
        new("Organization", "Positions", "Manage job titles and grades", "Positions",
            Permissions.ManageOrganization) { IsReady = false },
        new("Administration", "User accounts", "Create accounts, assign roles, reset passwords and disable access", "Users",
            Permissions.ManageUsers) { IsReady = false },
    ];

    public static IEnumerable<MenuItem> ItemsFor(ICurrentUser user) =>
        Items.Where(item => item.Permissions.Any(user.HasPermission));

    public static IReadOnlyList<MenuLink> LinksFor(ICurrentUser user, IUrlHelper url) =>
        [.. ItemsFor(user)
            .Where(item => item.IsReady)
            .Select(item => new MenuLink(item, url.Action("Index", item.Controller)!))];
}
