using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Web.Localization;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace HRMS.Web.Security;

/// <summary>
/// Runs before every action. A user who must change their password (new account or Admin reset, UC-04)
/// is sent to that page, whatever address they typed. A program that calls the API cannot use a page, so it gets 403.
/// </summary>
internal sealed class PasswordChangeFilter(ProblemDetailsFactory problems) : IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        var metadata = context.ActionDescriptor.EndpointMetadata;
        var isAllowed = metadata.OfType<AllowDuringPasswordChangeAttribute>().Any();

        if (!isAllowed && context.HttpContext.User.HasClaim(c => c.Type == AppClaims.MustChangePassword))
        {
            context.Result = metadata.OfType<ApiControllerAttribute>().Any()
                ? new ObjectResult(problems.CreateProblemDetails(
                    context.HttpContext,
                    StatusCodes.Status403Forbidden,
                    Texts.T(UserMessages.PasswordChangeRequiredTitle),
                    detail: Texts.T(UserMessages.PasswordChangeRequired)))
                : new RedirectToActionResult("ChangePassword", "Account", null);
        }
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}
