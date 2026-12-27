namespace HRMS.Web.Security;

/// <summary>Headers that tell the browser what a page of this site may do (docs/security.md).</summary>
public static class SecurityHeaders
{
    // Scripts and styles come from our own files only, so text that someone typed can never run as code.
    // Bootstrap draws its small icons as "data:" images.
    private const string ContentSecurityPolicy =
        "default-src 'self'; img-src 'self' data:; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            // Just before the answer leaves, because an error page starts with empty headers.
            context.Response.OnStarting(() =>
            {
                Add(context);
                return Task.CompletedTask;
            });

            return next(context);
        });

    private static void Add(HttpContext context)
    {
        var headers = context.Response.Headers;
        headers.XContentTypeOptions = "nosniff"; // Never guess another file type.
        headers.XFrameOptions = "DENY"; // No other site can show our pages inside its own.
        headers["Referrer-Policy"] = "same-origin"; // Our addresses hold record numbers.
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";

        // The API test page, which exists in Development only, brings its own inline styles.
        if (!context.Request.Path.StartsWithSegments("/swagger"))
        {
            headers.ContentSecurityPolicy = ContentSecurityPolicy;
        }

        // Personal data must not stay in the browser of a shared computer. The styles and scripts already have their own value.
        if (context.User.Identity?.IsAuthenticated == true && headers.CacheControl.Count == 0)
        {
            headers.CacheControl = "no-store";
        }
    }
}
