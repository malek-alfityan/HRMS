using HRMS.Application.Common;
using HRMS.Web.Localization;

using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>Base class for controllers with forms.</summary>
public abstract class AppController(IExceptionTranslator exceptionTranslator) : Controller
{
    /// <summary>
    /// Runs a use case from a form. When it fails for a reason the user can fix, the message is added to the
    /// form (next to its field when it has one) and the result is false, so the action shows the form again with what the user typed.
    /// Any other exception continues to the general error page.
    /// </summary>
    protected async Task<bool> TryRunAsync(Func<Task> useCase)
    {
        if (FormLanguage.IsChanging(HttpContext))
        {
            return false; // The same form in the other language.
        }

        try
        {
            await useCase();
            return true;
        }
        catch (Exception exception) when (exceptionTranslator.Translate(exception) is { } error)
        {
            FormLanguage.AddError(ControllerContext, error.Field ?? string.Empty, error.Message);
            return false;
        }
    }
}
