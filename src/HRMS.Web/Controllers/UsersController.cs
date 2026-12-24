using HRMS.Application.Common;
using HRMS.Application.Identity;
using HRMS.Application.Identity.Contracts;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>Login accounts: list, create, role, password, disable and enable (UC-03, UC-04). Admin only.</summary>
[Authorize(Policy = Permissions.ManageUsers)]
public class UsersController(IUserAccounts accounts, IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    [HttpGet]
    public async Task<IActionResult> Index(AccountQuery query, CancellationToken cancellationToken) =>
        View(new AccountListViewModel(await accounts.ListAsync(query, cancellationToken), query));

    [HttpGet]
    public Task<IActionResult> Create() => CreateFormAsync(new AccountCreateViewModel());

    [HttpPost]
    public async Task<IActionResult> Create(AccountCreateViewModel model)
    {
        var id = string.Empty;

        if (!ModelState.IsValid || !await TryRunAsync(async () => id = await accounts.CreateAsync(model.ToAccount())))
        {
            return await CreateFormAsync(model);
        }

        return BackToAccount(id, UserMessages.AccountCreated);
    }

    [HttpGet]
    public Task<IActionResult> Manage(string id) => ManagePageAsync(id);

    [HttpPost]
    public Task<IActionResult> ChangeRole(string id, ChangeRoleViewModel model) =>
        SaveAsync(id, () => accounts.ChangeRoleAsync(id, model.Role), UserMessages.AccountRoleChanged);

    [HttpPost]
    public Task<IActionResult> ResetPassword(string id, ResetPasswordViewModel model) =>
        SaveAsync(id, () => accounts.ResetPasswordAsync(id, model.TemporaryPassword), UserMessages.AccountPasswordReset);

    [HttpPost]
    public Task<IActionResult> Disable(string id) =>
        SaveAsync(id, () => accounts.DisableAsync(id), UserMessages.AccountDisabled);

    [HttpPost]
    public Task<IActionResult> Enable(string id) =>
        SaveAsync(id, () => accounts.EnableAsync(id), UserMessages.AccountEnabled);

    [HttpPost]
    public Task<IActionResult> Link(string id, LinkAccountViewModel model) =>
        SaveAsync(
            id, () => accounts.LinkToNewRecordAsync(id, model.EmployeeId!.Value, model.LinkPassword), UserMessages.AccountLinked);

    private async Task<IActionResult> SaveAsync(string id, Func<Task<bool>> save, string successMessage)
    {
        var isFound = true;

        if (!ModelState.IsValid || !await TryRunAsync(async () => isFound = await save()))
        {
            return await ManagePageAsync(id);
        }

        return isFound ? BackToAccount(id, successMessage) : NotFound();
    }

    private async Task<IActionResult> CreateFormAsync(AccountCreateViewModel model)
    {
        ViewData["Employees"] = await accounts.ListEmployeeOptionsAsync(HttpContext.RequestAborted);
        return View(model);
    }

    private async Task<IActionResult> ManagePageAsync(string id)
    {
        if (await accounts.FindAsync(id, HttpContext.RequestAborted) is not { } account)
        {
            return NotFound();
        }

        if (account.CanBeLinkedAgain)
        {
            ViewData["Employees"] = await accounts.ListEmployeeOptionsAsync(HttpContext.RequestAborted);
        }

        return View(nameof(Manage), account);
    }

    private RedirectToActionResult BackToAccount(string id, string message)
    {
        TempData["Success"] = message;
        return RedirectToAction(nameof(Manage), new { id });
    }
}
