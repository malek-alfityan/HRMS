using HRMS.Application.Identity.Contracts;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace HRMS.Web.Security;

/// <summary>
/// Runs before every action. A user who must change their password (new account or Admin reset, UC-04)
/// is sent to that page, whatever address they typed.
/// </summary>
internal sealed class PasswordChangeFilter : IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        var isAllowed = context.ActionDescriptor.EndpointMetadata.OfType<AllowDuringPasswordChangeAttribute>().Any();

        if (!isAllowed && context.HttpContext.User.HasClaim(c => c.Type == AppClaims.MustChangePassword))
        {
            context.Result = new RedirectToActionResult("ChangePassword", "Account", null);
        }
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}
