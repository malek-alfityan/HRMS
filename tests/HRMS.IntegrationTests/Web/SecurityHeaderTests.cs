using System.Net;

using HRMS.Application.Identity.Contracts;
using HRMS.IntegrationTests.Database;

namespace HRMS.IntegrationTests.Web;

/// <summary>The headers that protect the pages in the browser, also on errors, files and the API.</summary>
[Collection(DatabaseCollection.Name)]
public class SecurityHeaderTests : WebTest
{
    [DatabaseTheory]
    [InlineData("/", HttpStatusCode.OK)]
    [InlineData("/no-such-page", HttpStatusCode.NotFound)]
    [InlineData("/test-errors/unexpected", HttpStatusCode.InternalServerError)]
    [InlineData("/css/site.css", HttpStatusCode.OK)]
    [InlineData("/api/v1/departments", HttpStatusCode.OK)]
    public async Task EveryAnswer_HasTheHeaders(string url, HttpStatusCode expected)
    {
        var response = await (await SignedInAsync(Roles.HRManager)).GetAsync(url);

        Assert.Equal(expected, response.StatusCode);
        Assert.Contains("default-src 'self'", Header("Content-Security-Policy"));
        Assert.DoesNotContain("unsafe", Header("Content-Security-Policy"));
        Assert.Equal("nosniff", Header("X-Content-Type-Options"));
        Assert.Equal("DENY", Header("X-Frame-Options"));
        Assert.Equal("same-origin", Header("Referrer-Policy"));

        string Header(string name) => Assert.Single(response.Headers.GetValues(name));
    }

    [DatabaseTheory]
    [InlineData("/")]
    [InlineData("/api/v1/employees")]
    [InlineData("/Reports/Directory?export=true")]
    public async Task PersonalData_IsNotKeptByTheBrowser(string url)
    {
        var response = await (await SignedInAsync(Roles.HRManager)).GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [DatabaseFact]
    public async Task SignInCookie_IsSecure_AndHiddenFromScripts()
    {
        var response = await SignInAsync(NewClient(), (await AddUserAsync(Roles.Employee)).Email!, Password);

        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith(".AspNetCore.Identity.Application="));
        Assert.Contains("secure", cookie);
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=lax", cookie);
    }
}
