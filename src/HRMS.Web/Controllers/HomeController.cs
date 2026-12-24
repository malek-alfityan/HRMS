using HRMS.Application.Common;
using HRMS.Application.Employees.Contracts;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

public class HomeController(IEmployeeSummaries employeeSummaries, ICurrentUser currentUser, CompanyClock clock) : Controller
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        // The id comes from the login cookie, never from the address, so this is always the user's own record.
        var profile = await employeeSummaries.FindByUserIdAsync(currentUser.UserId!, cancellationToken);

        return View(new HomeViewModel(clock.Today, profile));
    }
}
