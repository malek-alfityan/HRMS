using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Application.LeaveManagement;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>The signed-in user's own record, read-only. The address has no id, so there is nothing to change in it.</summary>
public class MyProfileController(IEmployeeDirectory employees, ILeaveBalances balances, CompanyClock clock) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        if (await employees.FindOwnAsync(cancellationToken) is not { } profile)
        {
            return NotFound();
        }

        ViewData["LeaveBalances"] = new OwnLeaveBalancesViewModel(clock.Today.Year, await balances.ListOwnAsync(cancellationToken));
        return View(profile);
    }
}
