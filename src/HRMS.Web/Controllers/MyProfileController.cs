using HRMS.Application.Employees;

using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>The signed-in user's own record, read-only. The address has no id, so there is nothing to change in it.</summary>
public class MyProfileController(IEmployeeDirectory employees) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        await employees.FindOwnAsync(cancellationToken) is { } profile ? View(profile) : NotFound();
}
