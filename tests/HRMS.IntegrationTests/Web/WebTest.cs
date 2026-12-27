using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

using HRMS.Infrastructure.Identity;
using HRMS.IntegrationTests.Database;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace HRMS.IntegrationTests.Web;

/// <summary>Base for tests that use the site like a browser does: real pages, cookies and anti-forgery tokens.</summary>
public abstract partial class WebTest : IDisposable
{
    protected const string Password = "Correct_Pass1!";

    private readonly WebApp _app;

    /// <param name="checkSessionsOnEveryRequest">True checks signed-in users on every request instead of every few minutes.</param>
    protected WebTest(bool checkSessionsOnEveryRequest = false) =>
        _app = new WebApp(PhotoFolder, checkSessionsOnEveryRequest, ReplaceServices);

    /// <summary>Photos uploaded by the test, away from the real ones.</summary>
    protected string PhotoFolder { get; } = Path.Combine(Path.GetTempPath(), $"hrms-tests-{Guid.NewGuid():N}");

    public void Dispose()
    {
        _app.Dispose();
        if (Directory.Exists(PhotoFolder))
        {
            Directory.Delete(PhotoFolder, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    protected IServiceProvider Services => _app.Services;

    /// <summary>For a test that needs a fake instead of something outside the system.</summary>
    protected virtual void ReplaceServices(IServiceCollection services)
    {
    }

    protected HttpClient NewClient() => _app.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"), // The login cookie is sent over HTTPS only.
        AllowAutoRedirect = false,
    });

    protected async Task<ApplicationUser> AddUserAsync(string? role = null, bool mustChangePassword = false)
    {
        using var scope = _app.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var email = $"{Guid.NewGuid():N}@test.local";
        var user = new ApplicationUser { UserName = email, Email = email, MustChangePassword = mustChangePassword };
        Assert.True((await userManager.CreateAsync(user, Password)).Succeeded);

        if (role is not null)
        {
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            if (!await roleManager.RoleExistsAsync(role))
            {
                Assert.True((await roleManager.CreateAsync(new IdentityRole(role))).Succeeded);
            }

            Assert.True((await userManager.AddToRoleAsync(user, role)).Succeeded);
        }

        return user;
    }

    /// <summary>A new user with this role, already signed in.</summary>
    protected async Task<HttpClient> SignedInAsync(string role) => (await AddSignedInUserAsync(role)).Client;

    protected async Task<(HttpClient Client, ApplicationUser User)> AddSignedInUserAsync(string role)
    {
        var user = await AddUserAsync(role);
        return (await SignedInAsync(user), user);
    }

    protected async Task<HttpClient> SignedInAsync(ApplicationUser user)
    {
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);
        return client;
    }

    protected static Task<HttpResponseMessage> SignInAsync(HttpClient client, string email, string password, string? returnUrl = null) =>
        PostFormAsync(client, "/Account/Login", "/Account/Login", new()
        {
            ["Email"] = email,
            ["Password"] = password,
            ["ReturnUrl"] = returnUrl ?? string.Empty,
        });

    /// <summary>Opens the page, takes its anti-forgery token, then posts the form.</summary>
    protected static async Task<HttpResponseMessage> PostFormAsync(
        HttpClient client, string pageUrl, string postUrl, Dictionary<string, string> fields)
    {
        var page = await client.GetStringAsync(pageUrl);
        fields["__RequestVerificationToken"] = TokenPattern().Match(page).Groups[1].Value;
        return await client.PostAsync(postUrl, new FormUrlEncodedContent(fields));
    }

    /// <summary>Calls the API like a program does: takes the anti-forgery token first.</summary>
    protected static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string url, Dictionary<string, object?>? body = null)
    {
        var token = (await client.GetFromJsonAsync<JsonElement>("/api/v1/antiforgery-token")).GetProperty("token").GetString();
        var request = new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Add("RequestVerificationToken", token);
        return await client.SendAsync(request);
    }

    protected static async Task<string> HtmlAsync(HttpResponseMessage response) =>
        WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex TokenPattern();

    private sealed class WebApp(
        string photoFolder, bool checkSessionsOnEveryRequest, Action<IServiceCollection> replaceServices)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing"); // Not Development, so no sample data is written.
            builder.UseSetting("ConnectionStrings:Hrms", TestDatabase.ConnectionString);
            builder.UseSetting("Hrms:PhotoFolder", photoFolder);
            builder.UseSetting("Hrms:MissingCheckOutScanMinutes", "0"); // Tests run the searches themselves.
            builder.UseSetting("Hrms:SuspensionEndScanMinutes", "0");
            builder.UseSetting("Hrms:ContractEndScanMinutes", "0");
            builder.UseSetting("Hrms:RateLimits:SignInPerMinute", "10000"); // All tests come from the same address.
            builder.UseSetting("Hrms:RateLimits:ApiPerMinute", "10000");
            builder.ConfigureServices(services =>
                services.AddControllers().AddApplicationPart(typeof(WebTest).Assembly)); // The test controllers.
            builder.ConfigureTestServices(replaceServices);

            if (checkSessionsOnEveryRequest)
            {
                builder.ConfigureServices(services =>
                    services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero));
            }
        }
    }
}
