using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.LeaveManagement;
using HRMS.Domain.Employees;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>Activate, suspend, end service and renew the contract, each on its own page (UC-07 to UC-09).</summary>
[Authorize(Policy = Permissions.EditEmployees)]
[Route("Employees/[action]/{id:int}")]
public class EmployeeStatusController(
    IEmployeeAssignments assignments,
    IEmployeeStatusChanges statusChanges,
    ILeaveAtServiceEnd leave,
    CompanyClock clock,
    IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    [HttpGet]
    public Task<IActionResult> Activate(int id) =>
        OpenAsync(id, CanActivate, current => new EmployeeActionViewModel { RowVersion = current.RowVersion });

    [HttpPost]
    public Task<IActionResult> Activate(int id, EmployeeActionViewModel model) =>
        SaveAsync(id, model, CanActivate, () => statusChanges.ActivateAsync(id, model.RowVersion), UserMessages.EmployeeActivated);

    [HttpGet]
    public Task<IActionResult> Suspend(int id) =>
        OpenAsync(id, CanSuspend, current => new SuspendViewModel { RowVersion = current.RowVersion });

    [HttpPost]
    public Task<IActionResult> Suspend(int id, SuspendViewModel model) =>
        SaveAsync(
            id, model, CanSuspend, () => statusChanges.SuspendAsync(id, model.Reason, model.LastDay, model.RowVersion), UserMessages.EmployeeSuspended);

    /// <param name="reason">Chosen in advance, for example by the link on the Suspend page.</param>
    [HttpGet]
    public Task<IActionResult> EndService(int id, TerminationReason? reason) =>
        OpenAsync(id, _ => true, current => new EndServiceViewModel
        {
            Reason = reason,
            LastWorkingDay = clock.Today,
            RowVersion = current.RowVersion,
        });

    [HttpPost]
    public Task<IActionResult> EndService(int id, EndServiceViewModel model) =>
        SaveAsync(
            id, model, _ => true, () => statusChanges.EndServiceAsync(id, model.ToServiceEnd(), model.RowVersion), UserMessages.ServiceEnded);

    /// <summary>What happens to the leave, for the last working day in the form. The page asks again when the day changes.</summary>
    [HttpGet]
    public async Task<IActionResult> EndServiceLeave(int id, DateOnly? lastWorkingDay) =>
        lastWorkingDay is { } day && ModelState.IsValid
            ? PartialView("_EndServiceLeave", await leave.PreviewAsync(id, day, HttpContext.RequestAborted))
            : BadRequest();

    [HttpGet]
    public Task<IActionResult> RenewContract(int id) =>
        OpenAsync(id, CanRenew, current => new RenewContractViewModel
        {
            NewContractEndDate = current.ContractEndDate!.Value.AddYears(1),
            RowVersion = current.RowVersion,
        });

    [HttpPost]
    public Task<IActionResult> RenewContract(int id, RenewContractViewModel model) =>
        SaveAsync(
            id,
            model,
            CanRenew,
            () => statusChanges.RenewContractAsync(id, model.NewContractEndDate!.Value, model.RowVersion),
            UserMessages.ContractRenewed);

    // The same conditions decide which buttons the profile shows (_EmployeeActions).
    private static bool CanActivate(CurrentAssignment current) => current.Status != EmploymentStatus.Active;

    private static bool CanSuspend(CurrentAssignment current) => current.Status != EmploymentStatus.Suspended;

    private static bool CanRenew(CurrentAssignment current) => current.ContractEndDate is not null;

    private async Task<IActionResult> OpenAsync(
        int id, Func<CurrentAssignment, bool> isAllowed, Func<CurrentAssignment, EmployeeActionViewModel> createModel)
    {
        if (await assignments.FindCurrentAsync(id, HttpContext.RequestAborted) is not { } current)
        {
            return NotFound();
        }

        // An old link or a second tab: the profile shows what can be done now.
        return isAllowed(current) ? await FormAsync(id, current, createModel(current)) : BackToProfile(id);
    }

    private async Task<IActionResult> SaveAsync(
        int id, EmployeeActionViewModel model, Func<CurrentAssignment, bool> isAllowed, Func<Task<bool>> save, string successMessage)
    {
        if (await assignments.FindCurrentAsync(id, HttpContext.RequestAborted) is not { } current)
        {
            return NotFound();
        }

        if (!isAllowed(current))
        {
            return BackToProfile(id);
        }

        if (!ModelState.IsValid || !await TryRunAsync(save))
        {
            return await FormAsync(id, current, model);
        }

        TempData["Success"] = successMessage;
        return BackToProfile(id);
    }

    private async Task<IActionResult> FormAsync(int id, CurrentAssignment current, EmployeeActionViewModel model)
    {
        ViewData["Current"] = current;
        if (model is IHandoverForm && current.DirectReportCount > 0)
        {
            ViewData["ReportsManagers"] = await assignments.ListReportsManagerOptionsAsync(id, HttpContext.RequestAborted);
        }

        if (model is EndServiceViewModel { LastWorkingDay: { } lastWorkingDay })
        {
            ViewData["Leave"] = await leave.PreviewAsync(id, lastWorkingDay, HttpContext.RequestAborted);
        }

        return View(model);
    }

    private RedirectToActionResult BackToProfile(int id) => RedirectToAction("Details", "Employees", new { id });
}
