using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.Organization;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>The employee list and profiles (FR-02).</summary>
[Authorize(Policy = Permissions.ViewEmployees)]
public class EmployeesController(IEmployeeDirectory employees, IDepartmentService departments, ICurrentUser currentUser)
    : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(EmployeeQuery query, CancellationToken cancellationToken)
    {
        // An employee who may see only themselves has My profile instead of a list.
        if (!currentUser.HasPermission(Permissions.ViewAllEmployees)
            && !currentUser.HasPermission(Permissions.ViewDirectReports))
        {
            return Forbid();
        }

        return View(new EmployeeListViewModel(
            await employees.ListAsync(query, cancellationToken),
            await departments.ListOptionsAsync(cancellationToken),
            query));
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken) =>
        await employees.FindAsync(id, cancellationToken) is { } profile ? View(profile) : NotFound();
}
