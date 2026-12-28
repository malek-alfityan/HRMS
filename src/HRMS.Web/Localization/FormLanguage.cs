using System.Globalization;

using HRMS.Application.Common;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace HRMS.Web.Localization;

/// <summary>
/// Changes the language of a page with a form that the user filled in. The browser sends the form again, only to have the
/// page written in the other language with the same values and errors (see language-switch.js). Nothing is saved:
/// the actions ask <see cref="IsChanging"/> before they run a use case.
/// </summary>
public sealed class FormLanguage : IAsyncResourceFilter, IActionFilter
{
    // The names of the fields that language-switch.js adds to the form.
    public const string LanguageField = "form-language";
    public const string DraftField = "form-draft";
    public const string ErrorField = "form-error";
    public const string FileField = "form-file";
    public const string PasswordField = "form-password";

    private static readonly object ChangingKey = new();
    private static readonly object DraftKey = new();
    private static readonly object ErrorsKey = new();

    /// <summary>The request only changes the language, so it must not change any data.</summary>
    public static bool IsChanging(HttpContext context) => context.Items.ContainsKey(ChangingKey);

    /// <summary>The user filled in the form but did not send it yet, so the page does not show what is missing.</summary>
    public static bool IsDraft(HttpContext context) => context.Items.ContainsKey(DraftKey);

    /// <summary>
    /// Adds a message to the form in the language of the user, and remembers the English one for the language button.
    /// For what only the use case can find: the rules of the fields are checked again by themselves.
    /// </summary>
    public static void AddError(ActionContext context, string field, string message)
    {
        context.ModelState.AddModelError(field, Texts.Translate(message));
        context.HttpContext.Items[ErrorsKey] = Errors(context.HttpContext).Append($"{field}|{message}").ToList();
    }

    /// <summary>The errors of <see cref="AddError"/>, as "field|message" in English.</summary>
    public static IReadOnlyList<string> Errors(HttpContext context) =>
        context.Items[ErrorsKey] as IReadOnlyList<string> ?? [];

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var http = context.HttpContext;

        if (http.Request.HasFormContentType && http.Request.Form[LanguageField].ToString() is { Length: > 0 } chosen)
        {
            var language = Languages.Remember(http.Response, chosen);
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language); // For the rest of this request.
            http.Items[ChangingKey] = true;
            if (http.Request.Form.ContainsKey(DraftField))
            {
                http.Items[DraftKey] = true;
            }
        }

        await next();
    }

    public void OnActionExecuting(ActionExecutingContext context)
    {
        if (!IsChanging(context.HttpContext))
        {
            return;
        }

        var form = context.HttpContext.Request.Form;
        // Passwords are not sent for this, so they look empty here even when the user typed them.
        var hidden = IsDraft(context.HttpContext) ? context.ModelState.Keys : form[PasswordField].OfType<string>();
        foreach (var field in hidden.ToList())
        {
            if (context.ModelState.TryGetValue(field, out var entry))
            {
                entry.Errors.Clear();
                entry.ValidationState = ModelValidationState.Valid;
            }
        }

        foreach (var error in form[ErrorField].OfType<string>())
        {
            if (error.Split('|', 2) is [var field, var message])
            {
                AddError(context, field, message);
            }
        }

        foreach (var field in form[FileField].OfType<string>())
        {
            AddError(context, field, UserMessages.PhotoChooseAgain); // A browser cannot send a chosen file back to the page.
        }
    }

    public void OnActionExecuted(ActionExecutedContext context)
    {
    }
}
