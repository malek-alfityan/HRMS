using HRMS.Web.Localization;
using HRMS.Web.Security;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>The language button. Visitors need it too, on the sign-in page.</summary>
[AllowAnonymous]
[AllowDuringPasswordChange]
public class LanguageController : Controller
{
    [HttpPost]
    public IActionResult Change(string language, string? returnUrl)
    {
        Languages.Remember(Response, language == Languages.Arabic ? Languages.Arabic : Languages.English);

        // Only addresses inside this site, as for signing in.
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction("Index", "Home");
    }
}
