using HRMS.Application.Common;
using HRMS.Web.Models;
using HRMS.Web.Security;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>
/// The only place that shows errors outside a form. The user sees a clear message and a reference number;
/// the technical details go to the logs under the same number.
/// </summary>
[AllowAnonymous]
[AllowDuringPasswordChange]
[IgnoreAntiforgeryToken] // A failed form post is re-run here, and it must not be rejected a second time.
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public class ErrorController(IExceptionTranslator exceptionTranslator, ILogger<ErrorController> logger) : Controller
{
    /// <summary>An exception that no controller handled.</summary>
    [Route("/Error")]
    public IActionResult Unhandled()
    {
        var exception = HttpContext.Features.Get<IExceptionHandlerFeature>()?.Error;

        if (exception is null)
        {
            return NotFound(); // Someone opened /Error directly.
        }

        if (exceptionTranslator.Translate(exception) is { } error)
        {
            var statusCode = error.Kind == UserErrorKind.RuleViolation
                ? StatusCodes.Status400BadRequest
                : StatusCodes.Status409Conflict;

            return ErrorPage(statusCode, UserMessages.RequestNotCompletedTitle, error.Message);
        }

        logger.LogError(exception, "Unexpected error. Reference number: {ReferenceNumber}", HttpContext.TraceIdentifier);

        return ErrorPage(
            StatusCodes.Status500InternalServerError,
            UserMessages.UnexpectedErrorTitle,
            UserMessages.UnexpectedError,
            HttpContext.TraceIdentifier);
    }

    /// <summary>A response that ended with an error code and no content, such as 404.</summary>
    [Route("/Error/{statusCode:int}")]
    public IActionResult Status(int statusCode) => statusCode switch
    {
        StatusCodes.Status403Forbidden =>
            ErrorPage(statusCode, UserMessages.AccessDeniedTitle, UserMessages.AccessDenied),
        StatusCodes.Status404NotFound =>
            ErrorPage(statusCode, UserMessages.NotFoundTitle, UserMessages.NotFound),
        >= 400 and < 500 =>
            ErrorPage(statusCode, UserMessages.RequestNotCompletedTitle, UserMessages.InvalidRequest),
        >= 500 and < 600 => ErrorPage(
            statusCode, UserMessages.UnexpectedErrorTitle, UserMessages.UnexpectedError, HttpContext.TraceIdentifier),
        _ => NotFound(),
    };

    private ViewResult ErrorPage(int statusCode, string title, string message, string? referenceNumber = null)
    {
        Response.StatusCode = statusCode;
        return View("Error", new ErrorViewModel(title, message, referenceNumber));
    }
}
