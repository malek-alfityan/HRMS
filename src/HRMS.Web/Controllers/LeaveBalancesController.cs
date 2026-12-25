using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.LeaveManagement;
using HRMS.Application.Organization;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>Leave balances of all employees, and generating them for the year (UC-22). HR Manager only.</summary>
[Authorize(Policy = Permissions.ManageLeavePolicies)]
public class LeaveBalancesController(
    ILeaveBalances balances,
    ILeaveBalanceGeneration generation,
    IDepartmentService departments,
    IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    [HttpGet]
    public async Task<IActionResult> Index(LeaveBalanceQuery query, CancellationToken cancellationToken) =>
        View(new LeaveBalanceListViewModel(
            await balances.ListAsync(query, cancellationToken),
            await departments.ListOptionsAsync(cancellationToken),
            query,
            IsFiltered: query != new LeaveBalanceQuery { Page = query.Page }));

    /// <summary>The summary. Nothing is saved until the user confirms it.</summary>
    [HttpGet]
    public async Task<IActionResult> Generate(CancellationToken cancellationToken) =>
        View(await generation.PlanAsync(cancellationToken));

    [HttpPost]
    public async Task<IActionResult> Generate(string checksum)
    {
        if (!await TryRunAsync(() => generation.GenerateAsync(checksum)))
        {
            ModelState.Remove(nameof(checksum)); // The page must send the checksum of the new summary, not the old one.
            return View(await generation.PlanAsync(HttpContext.RequestAborted));
        }

        TempData["Success"] = UserMessages.LeaveBalancesGenerated;
        return RedirectToAction(nameof(Index));
    }
}
