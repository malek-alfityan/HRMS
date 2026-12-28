using System.Net;

using HRMS.Application.Identity.Contracts;
using HRMS.IntegrationTests.Database;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace HRMS.IntegrationTests.Web;

/// <summary>
/// Finds every page of the site and every address of the API by itself, so a page that someone adds later without protection fails here.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class PageSecurityTests : WebTest
{
    /// <summary>Open to visitors on purpose.</summary>
    private static readonly string[] PublicPages = ["Account.Login", "Language.Change", "Error.Unhandled", "Error.Status"];

    /// <summary>Open to every signed-in user, whatever their role: only their own data.</summary>
    private static readonly string[] PersonalControllers = ["Home", "Account", "MyProfile", "Notifications", "Error", "AntiforgeryApi", "Language"];

    [DatabaseFact]
    public async Task Visitor_CanOpenOnlyThePublicPages()
    {
        var visitor = NewClient();
        var pages = FindPages();
        Assert.True(pages.Count > 40, $"Only {pages.Count} pages were found."); // The search itself works.

        foreach (var page in pages.Where(p => !PublicPages.Contains(p.Name)))
        {
            var response = await visitor.SendAsync(new HttpRequestMessage(new HttpMethod(page.Method), page.Url));

            if (page.IsApi)
            {
                Assert.Equal((page, HttpStatusCode.Unauthorized), (page, response.StatusCode));
                continue;
            }

            Assert.Equal((page, HttpStatusCode.Redirect), (page, response.StatusCode));
            Assert.StartsWith("/Account/Login", response.Headers.Location!.PathAndQuery);
        }
    }

    [DatabaseFact]
    public void EveryPage_AsksForAPermission_UnlessItIsPersonal()
    {
        var withoutPermission = FindPages()
            .Where(page => !PersonalControllers.Contains(page.Action.ControllerName))
            .Where(page => !page.Action.EndpointMetadata.OfType<IAuthorizeData>().Any(a => a.Policy is not null))
            .Select(page => page.Name);

        Assert.Empty(withoutPermission);
    }

    [DatabaseFact]
    public void OnlyThePublicPages_AreMarkedAnonymous()
    {
        var anonymous = FindPages()
            .Where(page => page.Action.EndpointMetadata.OfType<IAllowAnonymous>().Any())
            .Select(page => page.Name)
            .Distinct();

        Assert.Equal(PublicPages.Order(), anonymous.Order());
    }

    [DatabaseFact]
    public async Task EveryForm_RefusesARequestWithoutTheAntiForgeryToken()
    {
        // Between them, these two may use every form.
        HttpClient[] clients = [await SignedInAsync(Roles.SystemAdministrator), await SignedInAsync(Roles.HRManager)];
        var forms = FindPages().Where(p => p.Method != HttpMethods.Get && !p.Name.StartsWith("Error.")).ToList();
        Assert.True(forms.Count > 15, $"Only {forms.Count} forms were found.");

        foreach (var form in forms)
        {
            var answers = new List<HttpStatusCode>();
            foreach (var client in clients)
            {
                answers.Add((await client.SendAsync(
                    new HttpRequestMessage(new HttpMethod(form.Method), form.Url) { Content = new FormUrlEncodedContent([]) })).StatusCode);
            }

            Assert.Contains((form, HttpStatusCode.BadRequest), answers.Select(answer => (form, answer)));
            Assert.All(answers, answer => Assert.True(
                answer is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden, $"{form.Url} answered {answer}."));
        }
    }

    private List<Page> FindPages()
    {
        var links = Services.GetRequiredService<LinkGenerator>();

        return
        [
            .. from action in Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items
                   .OfType<ControllerActionDescriptor>()
               where action.ControllerTypeInfo.Assembly == typeof(Program).Assembly // Not the test controllers.
               let url = links.GetPathByAction(
                   action.ActionName, action.ControllerName, new { id = 1, statusCode = 404 })
               from method in MethodsOf(action)
               select new Page(action, method, url ?? throw new InvalidOperationException($"No address for {action.DisplayName}.")),
        ];
    }

    // An action without [HttpGet] or [HttpPost] answers both.
    private static IEnumerable<string> MethodsOf(ControllerActionDescriptor action) =>
        action.EndpointMetadata.OfType<HttpMethodMetadata>().FirstOrDefault()?.HttpMethods
            ?? [HttpMethods.Get, HttpMethods.Post];

    private sealed record Page(ControllerActionDescriptor Action, string Method, string Url)
    {
        public string Name => $"{Action.ControllerName}.{Action.ActionName}";

        public bool IsApi => Action.EndpointMetadata.OfType<ApiControllerAttribute>().Any();

        public override string ToString() => $"{Method} {Url}";
    }
}
