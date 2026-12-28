using HRMS.Application.Common;
using HRMS.Web.Localization;
using HRMS.Web.Models;
using HRMS.Web.Security;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>
/// The only place that shows errors outside a form. The user sees a clear message and a reference number;
/// the technical details go to the logs under the same number. A request to the API gets the same message as Problem Details.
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

            return ErrorAnswer(statusCode, UserMessages.RequestNotCompletedTitle, error.Message, field: error.Field);
        }

        logger.LogError(exception, "Unexpected error. Reference number: {ReferenceNumber}", HttpContext.TraceIdentifier);

        return ErrorAnswer(
            StatusCodes.Status500InternalServerError,
            UserMessages.UnexpectedErrorTitle,
            UserMessages.UnexpectedError,
            HttpContext.TraceIdentifier);
    }

    /// <summary>A response that ended with an error code and no content, such as 404.</summary>
    [Route("/Error/{statusCode:int}")]
    public IActionResult Status(int statusCode) => statusCode switch
    {
        StatusCodes.Status401Unauthorized =>
            ErrorAnswer(statusCode, UserMessages.SignInRequiredTitle, UserMessages.SignInRequired),
        StatusCodes.Status403Forbidden =>
            ErrorAnswer(statusCode, UserMessages.AccessDeniedTitle, UserMessages.AccessDenied),
        StatusCodes.Status404NotFound =>
            ErrorAnswer(statusCode, UserMessages.NotFoundTitle, UserMessages.NotFound),
        StatusCodes.Status429TooManyRequests =>
            ErrorAnswer(statusCode, UserMessages.TooManyRequestsTitle, UserMessages.TooManyRequests),
        >= 400 and < 500 =>
            ErrorAnswer(statusCode, UserMessages.RequestNotCompletedTitle, UserMessages.InvalidRequest),
        >= 500 and < 600 => ErrorAnswer(
            statusCode, UserMessages.UnexpectedErrorTitle, UserMessages.UnexpectedError, HttpContext.TraceIdentifier),
        _ => NotFound(),
    };

    /// <param name="field">The input the message is about. Only the API uses it: a page shows the message as a whole.</param>
    private IActionResult ErrorAnswer(
        int statusCode, string title, string message, string? referenceNumber = null, string? field = null)
    {
        title = Texts.T(title);
        message = Texts.Translate(message);

        if (IsApiRequest())
        {
            var extensions = new Dictionary<string, object?>();
            if (referenceNumber is not null)
            {
                extensions["referenceNumber"] = referenceNumber;
            }

            if (field is not null)
            {
                extensions["errors"] = new Dictionary<string, string[]> { [field] = [message] }; // As for an invalid value.
            }

            return Problem(message, statusCode: statusCode, title: title, extensions: extensions);
        }

        Response.StatusCode = statusCode;
        return View("Error", new ErrorViewModel(title, message, referenceNumber));
    }

    // The request was re-run here, so its own path is only in the features.
    private bool IsApiRequest()
    {
        PathString path = HttpContext.Features.Get<IExceptionHandlerPathFeature>()?.Path
            ?? HttpContext.Features.Get<IStatusCodeReExecuteFeature>()?.OriginalPath;

        return path.StartsWithSegments("/api");
    }
}
