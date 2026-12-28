using HRMS.Application.Common;
using HRMS.Application.Identity;
using HRMS.Application.Identity.Contracts;
using HRMS.Web.Localization;
using HRMS.Web.Models;
using HRMS.Web.Security;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HRMS.Web.Controllers;

/// <summary>Sign in, sign out and change password (UC-01, UC-02).</summary>
[AllowDuringPasswordChange]
public class AccountController(IAccountService accountService) : Controller
{
    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null) =>
        User.Identity?.IsAuthenticated == true
            ? RedirectToLocal(returnUrl)
            : View(new LoginViewModel { ReturnUrl = returnUrl });

    [HttpPost]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Passwords)]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid || FormLanguage.IsChanging(HttpContext))
        {
            return View(model);
        }

        if (!await accountService.SignInAsync(model.Email, model.Password))
        {
            FormLanguage.AddError(ControllerContext, string.Empty, UserMessages.SignInFailed);
            return View(model);
        }

        return RedirectToLocal(model.ReturnUrl);
    }

    // POST only: a link or image on another site must not be able to sign the user out.
    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await accountService.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    public IActionResult ChangePassword()
    {
        ShowReasonIfForced();
        return View(new ChangePasswordViewModel());
    }

    [HttpPost]
    [EnableRateLimiting(RateLimits.Passwords)]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
    {
        if (ModelState.IsValid && !FormLanguage.IsChanging(HttpContext))
        {
            var problems = await accountService.ChangePasswordAsync(model.CurrentPassword, model.NewPassword);

            if (problems.Count == 0)
            {
                TempData["Success"] = UserMessages.PasswordChanged;
                return RedirectToAction("Index", "Home");
            }

            foreach (var problem in problems)
            {
                FormLanguage.AddError(ControllerContext, string.Empty, problem);
            }
        }

        ShowReasonIfForced();
        return View(model);
    }

    private void ShowReasonIfForced() =>
        ViewData["IsForced"] = User.HasClaim(c => c.Type == AppClaims.MustChangePassword);

    // Only addresses inside this site, so a crafted login link cannot send the user to a fake one.
    private IActionResult RedirectToLocal(string? returnUrl) =>
        Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl) : RedirectToAction("Index", "Home");
}
