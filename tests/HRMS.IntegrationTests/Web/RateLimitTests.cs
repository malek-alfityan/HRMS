using System.Net;
using System.Net.Http.Json;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.IntegrationTests.Database;
using HRMS.Web.Security;

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace HRMS.IntegrationTests.Web;

/// <summary>Too many requests in a minute, with small limits so the tests stay short.</summary>
[Collection(DatabaseCollection.Name)]
public class RateLimitTests : WebTest
{
    private const int Limit = 3;

    protected override void ReplaceServices(IServiceCollection services) =>
        services.AddSingleton(new RateLimitSettings(SignInPerMinute: Limit, ApiPerMinute: Limit));

    [DatabaseFact]
    public async Task PasswordsForManyAccounts_AreStopped_ButThePageStillOpens()
    {
        var user = await AddUserAsync(Roles.Employee);
        for (var i = 0; i < Limit; i++)
        {
            // Another account each time, so the lockout of one account never helps.
            Assert.Equal(HttpStatusCode.OK, (await SignInAsync(NewClient(), $"person{i}@test.local", Password)).StatusCode);
        }

        var refused = await SignInAsync(NewClient(), user.Email!, Password);

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.InRange(refused.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 1, 60);
        Assert.Contains(UserMessages.TooManyRequests, await HtmlAsync(refused));
        Assert.Equal(HttpStatusCode.OK, (await NewClient().GetAsync("/Account/Login")).StatusCode);
    }

    [DatabaseFact]
    public async Task ApiLimit_IsForEachUser_AndDoesNotStopThePages()
    {
        var busy = await SignedInAsync(Roles.HRManager);
        var other = await SignedInAsync(Roles.HRManager);
        for (var i = 0; i < Limit; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await busy.GetAsync("/api/v1/departments")).StatusCode);
        }

        var refused = await busy.GetAsync("/api/v1/employees"); // One limit for the whole API.

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal(UserMessages.TooManyRequests, (await refused.Content.ReadFromJsonAsync<ProblemDetails>())!.Detail);
        Assert.Equal(HttpStatusCode.OK, (await busy.GetAsync("/Departments")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await other.GetAsync("/api/v1/departments")).StatusCode);
    }
}
