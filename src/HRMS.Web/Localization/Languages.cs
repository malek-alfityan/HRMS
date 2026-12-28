using System.ComponentModel.DataAnnotations;
using System.Globalization;

using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

using static HRMS.Web.Localization.Texts;

namespace HRMS.Web.Localization;

/// <summary>The two languages of the site, and how the language of a request is chosen.</summary>
public static class Languages
{
    public const string English = "en";
    public const string Arabic = "ar";

    /// <summary>In the address of a report: the language of its file, which can be another one than the site's.</summary>
    public const string AddressKey = "language";

    public static bool IsArabic => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == Arabic;

    public static string Current => IsArabic ? Arabic : English;

    /// <summary>The value of "dir" on the page.</summary>
    public static string Direction => IsArabic ? "rtl" : "ltr";

    public static IMvcBuilder AddLanguages(this IMvcBuilder mvc)
    {
        mvc.Services.AddLocalization();
        mvc.Services.Configure<RequestLocalizationOptions>(options =>
        {
            // Only the words change. Numbers and dates are written the same way in both languages.
            options.DefaultRequestCulture = new RequestCulture(English);
            options.SupportedCultures = [CultureInfo.GetCultureInfo(English)];
            options.SupportedUICultures = [CultureInfo.GetCultureInfo(English), CultureInfo.GetCultureInfo(Arabic)];

            // Not the language of the browser: the site is in English until the user chooses.
            options.RequestCultureProviders =
            [
                new QueryStringRequestCultureProvider { QueryStringKey = AddressKey, UIQueryStringKey = AddressKey },
                new CookieRequestCultureProvider(),
            ];
        });

        // The names of the fields and the messages of their rules, also those checked in the browser.
        mvc.AddDataAnnotationsLocalization(options =>
            options.DataAnnotationLocalizerProvider = (_, factory) => factory.Create(typeof(Texts)));
        mvc.Services.PostConfigure<MvcOptions>(options =>
        {
            TranslateBindingMessages(options);
            options.ModelMetadataDetailsProviders.Add(new RequiredMessage());
        });

        return mvc;
    }

    /// <summary>Keeps the choice in this browser for a year.</summary>
    /// <returns>The language: English when it is not one of ours.</returns>
    public static string Remember(HttpResponse response, string? chosen)
    {
        var language = chosen == Arabic ? Arabic : English;
        response.Cookies.Append(
            CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(English, language)),
            new CookieOptions
            {
                MaxAge = TimeSpan.FromDays(365),
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Lax,
                IsEssential = true,
            });
        return language;
    }

    // The messages of ASP.NET Core for a value that does not fit its field, such as letters in a number.
    private static void TranslateBindingMessages(MvcOptions options)
    {
        var messages = options.ModelBindingMessageProvider;
        messages.SetValueMustNotBeNullAccessor(value => T("The value '{0}' is invalid.", value));
        messages.SetValueIsInvalidAccessor(value => T("The value '{0}' is invalid.", value));
        messages.SetNonPropertyAttemptedValueIsInvalidAccessor(value => T("The value '{0}' is not valid.", value));
        messages.SetAttemptedValueIsInvalidAccessor((value, field) => T("The value '{0}' is not valid for {1}.", value, field));
        messages.SetUnknownValueIsInvalidAccessor(field => T("The supplied value is invalid for {0}.", field));
        messages.SetNonPropertyUnknownValueIsInvalidAccessor(() => T("The supplied value is invalid."));
        messages.SetValueMustBeANumberAccessor(field => T("The field {0} must be a number.", field));
        messages.SetNonPropertyValueMustBeANumberAccessor(() => T("The field must be a number."));
        messages.SetMissingBindRequiredValueAccessor(field => T("A value for the '{0}' parameter or property was not provided.", field));
        messages.SetMissingKeyOrValueAccessor(() => T("A value is required."));
        messages.SetMissingRequestBodyRequiredValueAccessor(() => T("A non-empty request body is required."));
    }

    /// <summary>ASP.NET Core adds [Required] by itself to a value that cannot be null, with a message only in English.</summary>
    private sealed class RequiredMessage : IValidationMetadataProvider
    {
        public void CreateValidationMetadata(ValidationMetadataProviderContext context)
        {
            foreach (var required in context.ValidationMetadata.ValidatorMetadata.OfType<RequiredAttribute>())
            {
                required.ErrorMessage ??= "The {0} field is required.";
            }
        }
    }
}
