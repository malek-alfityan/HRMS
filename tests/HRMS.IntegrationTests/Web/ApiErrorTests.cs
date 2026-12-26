using System.Net;
using System.Text.Json;

using HRMS.Application.Common;

using Microsoft.AspNetCore.Mvc.Testing;

namespace HRMS.IntegrationTests.Web;

/// <summary>The same failures as in ErrorHandlingTests, asked for by a program: JSON instead of a page.</summary>
public class ApiErrorTests(ErrorHandlingTests.WebApp app) : IClassFixture<ErrorHandlingTests.WebApp>
{
    private readonly HttpClient _client = app.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    [Theory]
    [InlineData("rule", HttpStatusCode.BadRequest, "The end date cannot be before the start date.")]
    [InlineData("conflict", HttpStatusCode.Conflict, UserMessages.RecordChangedByAnotherUser)]
    [InlineData("status/400", HttpStatusCode.BadRequest, UserMessages.InvalidRequest)]
    [InlineData("status/401", HttpStatusCode.Unauthorized, UserMessages.SignInRequired)]
    [InlineData("status/403", HttpStatusCode.Forbidden, UserMessages.AccessDenied)]
    [InlineData("status/404", HttpStatusCode.NotFound, UserMessages.NotFound)]
    public async Task Error_IsProblemDetailsWithTheMessageOfThePage(string kind, HttpStatusCode expected, string message)
    {
        var problem = await GetProblemAsync(kind, expected);

        Assert.Equal(message, problem.GetProperty("detail").GetString());
        Assert.False(problem.TryGetProperty("referenceNumber", out _));
    }

    [Fact]
    public async Task RuleAboutOneField_NamesTheField()
    {
        var problem = await GetProblemAsync("field", HttpStatusCode.BadRequest);

        Assert.Equal("The end date is not valid.", problem.GetProperty("errors").GetProperty("EndDate")[0].GetString());
    }

    [Fact]
    public async Task UnexpectedError_HasAReferenceNumberAndNoTechnicalDetails()
    {
        var problem = await GetProblemAsync("unexpected", HttpStatusCode.InternalServerError);

        Assert.Equal(UserMessages.UnexpectedError, problem.GetProperty("detail").GetString());
        Assert.NotEmpty(problem.GetProperty("referenceNumber").GetString()!);
        Assert.DoesNotContain("AspNetUsers", problem.GetRawText());
        Assert.DoesNotContain("InvalidOperationException", problem.GetRawText());
    }

    private async Task<JsonElement> GetProblemAsync(string kind, HttpStatusCode expected)
    {
        var response = await _client.GetAsync($"/api/test-errors/{kind}");

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
    }
}
