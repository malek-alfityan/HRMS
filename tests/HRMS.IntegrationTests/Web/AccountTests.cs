using System.Net;
using System.Text.RegularExpressions;

using HRMS.Application.Common;
using HRMS.Domain.Audit;
using HRMS.Infrastructure.Identity;
using HRMS.IntegrationTests.Database;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRMS.IntegrationTests.Web;

/// <summary>Signs in through the real pages, with cookies and anti-forgery tokens, like a browser does.</summary>
[Collection(DatabaseCollection.Name)]
public sealed partial class AccountTests(TestDatabase database) : IDisposable
{
    private const string Password = "Correct_Pass1!";
    private const string NewPassword = "Another_Pass2!";

    private readonly WebApp _app = new();

    public void Dispose() => _app.Dispose();

    [DatabaseTheory]
    [InlineData("/")]
    [InlineData("/Account/ChangePassword")]
    [InlineData("/no-such-page")] // A visitor does not even learn which pages exist.
    public async Task Visitor_IsSentToTheLoginPage(string url)
    {
        var response = await NewClient().GetAsync(url);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Account/Login", response.Headers.Location!.PathAndQuery);
    }

    [DatabaseFact]
    public async Task LoginPage_AndItsStyles_AreOpenToVisitors()
    {
        var client = NewClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Account/Login")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/css/site.css")).StatusCode);
    }

    [DatabaseFact]
    public async Task CorrectPassword_OpensTheRequestedPage_AndIsAudited()
    {
        var user = await AddUserAsync();
        var client = NewClient();

        var response = await SignInAsync(client, user.Email!, Password, returnUrl: "/Home/Privacy");

        Assert.Equal("/Home/Privacy", response.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/")).StatusCode);
        var log = Assert.Single(await LogsOfAsync(user));
        Assert.Equal("Auth.LoginSucceeded", log.Action);
        Assert.Equal(user.Id, log.ActorUserId);
        Assert.NotNull(log.CorrelationId);
    }

    [DatabaseFact]
    public async Task ReturnUrlOfAnotherSite_IsIgnored()
    {
        var user = await AddUserAsync();

        var response = await SignInAsync(NewClient(), user.Email!, Password, returnUrl: "https://evil.example");

        Assert.Equal("/", response.Headers.Location!.OriginalString);
    }

    [DatabaseFact]
    public async Task WrongPasswordAndUnknownEmail_ShowTheSameMessage()
    {
        var user = await AddUserAsync();

        var wrongPassword = await SignInAsync(NewClient(), user.Email!, "Wrong_Pass1!");
        var unknownEmail = await SignInAsync(NewClient(), "nobody@test.local", Password);

        Assert.Contains(UserMessages.SignInFailed, await HtmlAsync(wrongPassword));
        Assert.Contains(UserMessages.SignInFailed, await HtmlAsync(unknownEmail));
        var log = Assert.Single(await LogsOfAsync(user));
        Assert.Equal("Auth.LoginFailed", log.Action);
        Assert.Equal(AuditOutcome.Failure, log.Outcome);
        Assert.Null(log.ActorUserId);
    }

    [DatabaseFact]
    public async Task FiveWrongPasswords_LockTheAccount()
    {
        var user = await AddUserAsync();
        var client = NewClient();

        for (var i = 0; i < 5; i++)
        {
            await SignInAsync(client, user.Email!, "Wrong_Pass1!");
        }

        var response = await SignInAsync(client, user.Email!, Password); // Correct, but too late.

        Assert.Contains(UserMessages.SignInFailed, await HtmlAsync(response));
        Assert.Equal("Auth.LoginBlocked", (await LogsOfAsync(user))[^1].Action);
    }

    [DatabaseFact]
    public async Task LoginWithoutAntiForgeryToken_IsRejected()
    {
        var response = await NewClient().PostAsync("/Account/Login", new FormUrlEncodedContent([]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(UserMessages.InvalidRequest, await HtmlAsync(response));
    }

    [DatabaseFact]
    public async Task Logout_EndsTheSession()
    {
        var user = await AddUserAsync();
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);

        await PostFormAsync(client, "/", "/Account/Logout", []);

        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/")).StatusCode);
        Assert.Equal("Auth.LoggedOut", (await LogsOfAsync(user))[^1].Action);
    }

    [DatabaseFact]
    public async Task ForcedChange_BlocksEveryPageUntilThePasswordIsChanged()
    {
        var user = await AddUserAsync(mustChangePassword: true);
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);

        var blocked = await client.GetAsync("/");
        Assert.Equal("/Account/ChangePassword", blocked.Headers.Location!.OriginalString);

        // Typing the temporary password again must not count as a change.
        var same = await ChangePasswordAsync(client, Password, Password);
        Assert.Contains(UserMessages.NewPasswordSameAsCurrent, await HtmlAsync(same));
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/")).StatusCode);

        var changed = await ChangePasswordAsync(client, Password, NewPassword);
        Assert.Equal("/", changed.Headers.Location!.OriginalString);
        Assert.Contains(UserMessages.PasswordChanged, await HtmlAsync(await client.GetAsync("/")));

        await using var db = database.CreateContext();
        Assert.False((await db.Users.SingleAsync(u => u.Id == user.Id)).MustChangePassword);
        Assert.Equal("Auth.PasswordChanged", (await LogsOfAsync(user))[^1].Action);
    }

    [DatabaseFact]
    public async Task ChangePassword_OldOneStopsWorking_NewOneWorks()
    {
        var user = await AddUserAsync();
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);
        await ChangePasswordAsync(client, Password, NewPassword);

        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(NewClient(), user.Email!, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await SignInAsync(NewClient(), user.Email!, NewPassword)).StatusCode);
    }

    [DatabaseTheory]
    [InlineData("Wrong_Pass1!", NewPassword, UserMessages.CurrentPasswordIncorrect)]
    [InlineData(Password, "alllowercase", "Passwords must have at least one uppercase")]
    public async Task ChangePassword_ExplainsWhatIsWrong(string current, string next, string message)
    {
        var user = await AddUserAsync();
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);

        var response = await ChangePasswordAsync(client, current, next);

        Assert.Contains(message, await HtmlAsync(response));
        Assert.Equal("Auth.PasswordChangeFailed", (await LogsOfAsync(user))[^1].Action);
    }

    private HttpClient NewClient() => _app.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"), // The login cookie is sent over HTTPS only.
        AllowAutoRedirect = false,
    });

    private async Task<ApplicationUser> AddUserAsync(bool mustChangePassword = false)
    {
        using var scope = _app.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var email = $"{Guid.NewGuid():N}@test.local";
        var user = new ApplicationUser { UserName = email, Email = email, MustChangePassword = mustChangePassword };
        Assert.True((await userManager.CreateAsync(user, Password)).Succeeded);
        return user;
    }

    private async Task<List<AuditLog>> LogsOfAsync(ApplicationUser user)
    {
        await using var db = database.CreateContext();
        return await db.AuditLogs.AsNoTracking()
            .Where(l => l.EntityName == "User" && l.EntityId == user.Id)
            .OrderBy(l => l.Id)
            .ToListAsync();
    }

    private static Task<HttpResponseMessage> SignInAsync(HttpClient client, string email, string password, string? returnUrl = null) =>
        PostFormAsync(client, "/Account/Login", "/Account/Login", new()
        {
            ["Email"] = email,
            ["Password"] = password,
            ["ReturnUrl"] = returnUrl ?? string.Empty,
        });

    private static Task<HttpResponseMessage> ChangePasswordAsync(HttpClient client, string current, string next) =>
        PostFormAsync(client, "/Account/ChangePassword", "/Account/ChangePassword", new()
        {
            ["CurrentPassword"] = current,
            ["NewPassword"] = next,
            ["ConfirmPassword"] = next,
        });

    /// <summary>Opens the page, takes its anti-forgery token, then posts the form.</summary>
    private static async Task<HttpResponseMessage> PostFormAsync(
        HttpClient client, string pageUrl, string postUrl, Dictionary<string, string> fields)
    {
        var page = await client.GetStringAsync(pageUrl);
        fields["__RequestVerificationToken"] = TokenPattern().Match(page).Groups[1].Value;
        return await client.PostAsync(postUrl, new FormUrlEncodedContent(fields));
    }

    private static async Task<string> HtmlAsync(HttpResponseMessage response) =>
        WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex TokenPattern();

    private sealed class WebApp : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing"); // Not Development, so no sample data is written.
            builder.UseSetting("ConnectionStrings:Hrms", TestDatabase.ConnectionString);
        }
    }
}
