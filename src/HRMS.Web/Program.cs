using System.Text.Json.Serialization;

using HRMS.Application;
using HRMS.Application.Audit.Contracts;
using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Infrastructure;
using HRMS.Infrastructure.Persistence.Seeding;
using HRMS.Web.Localization;
using HRMS.Web.Security;
using HRMS.Web.Services;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.EventLog;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false); // Do not tell visitors which server we use.

// Logging: built-in Microsoft.Extensions.Logging only (no third-party libraries).
builder.Logging.ClearProviders();
if (builder.Environment.IsDevelopment())
{
    // Readable one-line console output for developers.
    builder.Logging.AddSimpleConsole(options =>
    {
        options.SingleLine = true;
        options.TimestampFormat = "yyyy-MM-dd HH:mm:ss ";
    });
}
else
{
    // Structured JSON output (one JSON object per log line), timestamps in UTC.
    builder.Logging.AddJsonConsole(options =>
    {
        options.UseUtcTimestamp = true;
        options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
    });

    // The console window is gone after a restart, so warnings and errors also go to the Windows Event Log
    // (level in "Logging:EventLog"). Not in the tests, which would fill the log of the developer.
    if (OperatingSystem.IsWindows() && builder.Environment.IsProduction())
    {
        builder.Logging.AddEventLog(new EventLogSettings { SourceName = "HRMS" });
    }
}

var isSetup = args.Contains(SetupCommand.Argument);
var isUpdate = args.Contains("--update-database");
if (isSetup || isUpdate)
{
    builder.Logging.AddFilter(level => level >= LogLevel.Warning); // Otherwise the logs hide the questions.
}

// Add services to the container.
builder.Services.AddControllersWithViews(options =>
{
    // Every form post must carry the anti-forgery token (CSRF protection), without repeating it per action.
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    options.Filters.Add<PasswordChangeFilter>();
    options.Filters.Add<FormLanguage>();
})
.AddLanguages()
.AddJsonOptions(options =>
{
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)); // "Active", not 1.
    options.AllowInputFormatterExceptionMessages = false; // Those messages name our classes.
});

// API: an answer without a body, such as NotFound(), gets its Problem Details from ErrorController like every other error.
builder.Services.Configure<ApiBehaviorOptions>(options => options.SuppressMapClientErrors = true);
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddOpenApi("v1", options => options.AddSchemaTransformer((schema, context, _) =>
    {
        if (context.JsonTypeInfo.Type == typeof(byte[]))
        {
            schema.Format = null; // The version of a record is text to copy; as "byte" the page asks for a file.
        }

        return Task.CompletedTask;
    }));

    // The documentation reads its own JSON settings, so it must be told about the names too.
    builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
}

builder.Services.AddAntiforgery(options => options.Cookie.SecurePolicy = CookieSecurePolicy.Always);

// Closed by default: every page needs a signed-in user unless it is marked [AllowAnonymous].
var authorization = builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// One policy per permission, used as [Authorize(Policy = Permissions.EditEmployees)].
foreach (var permission in Permissions.All)
{
    authorization.AddPolicy(permission, policy => policy.RequireRole(Permissions.RolesWith(permission)));
}
builder.Services.AddRateLimits(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddScoped<IAuditContext, HttpAuditContext>();
builder.Services.AddScoped<AssignmentOptions>();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

if (isSetup)
{
    return await SetupCommand.ForConsole(app.Services).RunAsync(); // Prepares the database; the site does not start.
}

if (isUpdate)
{
    await app.Services.UpdateDatabaseAsync(); // Applies the new migrations (deploy/Update-Database.ps1); the site does not start.
    return 0;
}

if (app.Environment.IsProduction())
{
    HostNames.EnsureChosen(app.Configuration["AllowedHosts"]);
}

// Structured logging: {Environment} is a named field, not string concatenation.
app.Logger.LogInformation("HRMS started in {Environment} environment", app.Environment.EnvironmentName);

if (app.Environment.IsDevelopment())
{
    // Sample departments, leave types and one test account per role (skipped if already there).
    await app.Services.SeedDevelopmentDataAsync();
}

// Configure the HTTP request pipeline.
app.UseSecurityHeaders();
app.UseRequestLocalization(); // Before the error page, which is also in the language of the user.

// The same error page in every environment, so technical details never reach the screen.
// The full exception is in the logs (the console window during development).
app.UseExceptionHandler("/Error");
app.UseStatusCodePagesWithReExecute("/Error/{0}");

if (!app.Environment.IsDevelopment())
{
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication(); // Reads the login cookie: who is the user?
app.UseRateLimiter();    // After the cookie, because the API counts for each user.
app.UseAuthorization();  // Checks roles and policies: may they do this?

if (app.Environment.IsDevelopment())
{
    // The API documentation, with a page to try it at /swagger. Both ask to sign in, like every page.
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "HRMS API v1");

        // A request that changes data needs the anti-forgery token, so the page asks for one first.
        // The library takes this text apart, so it must keep the form (request) => { ... } and cannot use await.
        options.UseRequestInterceptor("""
            (request) => {
                if (!request.method || request.method === 'GET') {
                    return request;
                }
                return fetch('/api/v1/antiforgery-token')
                    .then(response => response.json())
                    .then(answer => {
                        request.headers['RequestVerificationToken'] = answer.token;
                        return request;
                    });
            }
            """);
    });
}

app.MapStaticAssets().AllowAnonymous(); // The login page needs its styles.

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
return 0;
