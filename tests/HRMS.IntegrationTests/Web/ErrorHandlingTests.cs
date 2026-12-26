using System.Net;

using HRMS.Application.Common;
using HRMS.Domain.Common;
using HRMS.Web.Controllers;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRMS.IntegrationTests.Web;

/// <summary>Runs the real web pipeline in memory and checks what the user sees when something goes wrong.</summary>
public class ErrorHandlingTests(ErrorHandlingTests.WebApp app) : IClassFixture<ErrorHandlingTests.WebApp>
{
    private readonly HttpClient _client = app.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    [Fact]
    public async Task UnexpectedError_ShowsReferenceNumberAndNoTechnicalDetails()
    {
        var (status, html) = await GetAsync("/test-errors/unexpected");

        Assert.Equal(HttpStatusCode.InternalServerError, status);
        Assert.Contains(UserMessages.UnexpectedError, html);
        Assert.Contains("Reference number:", html);
        Assert.DoesNotContain("AspNetUsers", html);
        Assert.DoesNotContain("InvalidOperationException", html);
        Assert.DoesNotContain("   at ", html);
    }

    [Fact]
    public async Task DomainError_OutsideAForm_ShowsItsMessage()
    {
        var (status, html) = await GetAsync("/test-errors/rule");

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("The end date cannot be before the start date.", html);
        Assert.DoesNotContain("Reference number:", html);
    }

    [Fact]
    public async Task ConcurrencyError_OutsideAForm_IsConflict()
    {
        var (status, html) = await GetAsync("/test-errors/conflict");

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Contains(UserMessages.RecordChangedByAnotherUser, html);
    }

    [Theory]
    [InlineData("/test-errors/status/404", HttpStatusCode.NotFound, UserMessages.NotFound)]
    [InlineData("/Error", HttpStatusCode.NotFound, UserMessages.NotFound)]
    [InlineData("/test-errors/status/403", HttpStatusCode.Forbidden, UserMessages.AccessDenied)]
    [InlineData("/test-errors/status/400", HttpStatusCode.BadRequest, UserMessages.InvalidRequest)]
    public async Task ErrorStatusCodes_ShowAFriendlyPage(string url, HttpStatusCode expected, string message)
    {
        var (status, html) = await GetAsync(url);

        Assert.Equal(expected, status);
        Assert.Contains(message, html);
    }

    [Theory]
    [InlineData("rule", "The end date cannot be before the start date.")]
    [InlineData("conflict", UserMessages.RecordChangedByAnotherUser)]
    public async Task ErrorInsideAForm_IsAddedToTheForm(string kind, string message)
    {
        var response = await _client.PostAsync($"/test-errors/form/{kind}", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode); // The form again, not an error page.
        Assert.Equal(message, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task UnexpectedErrorInsideAForm_GoesToTheErrorPage()
    {
        var response = await _client.PostAsync("/test-errors/form/unexpected", null);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains(UserMessages.UnexpectedErrorTitle, await response.Content.ReadAsStringAsync());
    }

    private async Task<(HttpStatusCode Status, string Html)> GetAsync(string url)
    {
        var response = await _client.GetAsync(url);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    /// <summary>The real app plus the test controller below. These requests never open the database.</summary>
    public sealed class WebApp : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing"); // Not Development, so no sample data is written.
            builder.UseSetting("ConnectionStrings:Hrms", "Server=unused;Database=unused");
            builder.ConfigureServices(services =>
                services.AddControllers().AddApplicationPart(typeof(ErrorHandlingTests).Assembly));
        }
    }
}

/// <summary>Fails on purpose in every way the app must handle.</summary>
[Route("test-errors")]
[Route("api/test-errors")]
[AllowAnonymous]
[IgnoreAntiforgeryToken]
public class TestErrorsController(IExceptionTranslator exceptionTranslator) : AppController(exceptionTranslator)
{
    [HttpGet("{kind}")]
    public IActionResult Fail(string kind) => throw ExceptionFor(kind);

    [HttpGet("status/{statusCode:int}")]
    public IActionResult Status(int statusCode) => StatusCode(statusCode);

    [HttpPost("form/{kind}")]
    public async Task<IActionResult> Save(string kind)
    {
        var saved = await TryRunAsync(() => throw ExceptionFor(kind));

        return Content(saved ? "saved" : ModelState[string.Empty]!.Errors.Single().ErrorMessage);
    }

    private static Exception ExceptionFor(string kind) => kind switch
    {
        "field" => new DomainException("The end date is not valid.", "EndDate"),
        "rule" => new DomainException("The end date cannot be before the start date."),
        "conflict" => new DbUpdateConcurrencyException("0 rows affected in AspNetUsers"),
        _ => new InvalidOperationException("Invalid object name 'AspNetUsers'."),
    };
}
