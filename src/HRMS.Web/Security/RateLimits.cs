using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;

using Microsoft.AspNetCore.RateLimiting;

namespace HRMS.Web.Security;

/// <param name="SignInPerMinute">Setting Hrms:RateLimits:SignInPerMinute, for each computer.</param>
/// <param name="ApiPerMinute">Setting Hrms:RateLimits:ApiPerMinute, for each user.</param>
public sealed record RateLimitSettings(int SignInPerMinute, int ApiPerMinute);

/// <summary>How many requests one computer or user may send in a minute (docs/security.md). More get the answer 429.</summary>
public static class RateLimits
{
    /// <summary>
    /// Forms that check a password. The lockout protects one account from many passwords; this stops one computer
    /// from trying a password on many accounts.
    /// </summary>
    public const string Passwords = "Passwords";

    public const string Api = "Api";

    public static IServiceCollection AddRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(configuration.GetSection("Hrms:RateLimits").Get<RateLimitSettings>()
            ?? throw new InvalidOperationException("Section 'Hrms:RateLimits' is missing from configuration."));

        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests; // ErrorController writes the message.
            options.OnRejected = (context, _) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        Math.Ceiling(wait.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                }

                // In the logs and not in the audit log: an attack would fill the audit log with thousands of rows.
                context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                    .CreateLogger(typeof(RateLimits))
                    .LogWarning(
                        "Too many requests to {Path} from {Address}",
                        context.HttpContext.Request.Path,
                        context.HttpContext.Connection.RemoteIpAddress);
                return ValueTask.CompletedTask;
            };

            options.AddPolicy(Passwords, context => PerMinute(AddressOf(context), Settings(context).SignInPerMinute));
            options.AddPolicy(Api, context => PerMinute(
                context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? AddressOf(context), Settings(context).ApiPerMinute));
        });
    }

    private static RateLimitPartition<string> PerMinute(string who, int limit) =>
        RateLimitPartition.GetFixedWindowLimiter(who, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = limit,
            Window = TimeSpan.FromMinutes(1),
        });

    private static RateLimitSettings Settings(HttpContext context) =>
        context.RequestServices.GetRequiredService<RateLimitSettings>();

    private static string AddressOf(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
