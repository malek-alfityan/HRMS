using System.Net;
using System.Net.Http.Json;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Organization;
using HRMS.IntegrationTests.Database;
using HRMS.Web.Api;

using Microsoft.AspNetCore.Mvc;

namespace HRMS.IntegrationTests.Web;

[Collection(DatabaseCollection.Name)]
public class DepartmentsApiTests(TestDatabase database) : WebTest
{
    private const string Url = "/api/v1/departments";

    [DatabaseTheory]
    [InlineData(Roles.HRManager, HttpStatusCode.OK)]
    [InlineData(Roles.SystemAdministrator, HttpStatusCode.Forbidden)]
    [InlineData(Roles.HROfficer, HttpStatusCode.Forbidden)]
    [InlineData(Roles.DepartmentManager, HttpStatusCode.Forbidden)]
    [InlineData(Roles.Employee, HttpStatusCode.Forbidden)]
    [InlineData(Roles.Auditor, HttpStatusCode.Forbidden)]
    public async Task OnlyTheRolesOfThePage_GetTheList(string role, HttpStatusCode expected)
    {
        var client = await SignedInAsync(role);

        Assert.Equal(expected, (await client.GetAsync(Url)).StatusCode);
        Assert.Equal(expected, (await client.GetAsync("/Departments")).StatusCode);
    }

    [DatabaseFact]
    public async Task List_FiltersLikeThePage()
    {
        var code = $"A{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        await using (var db = database.CreateContext())
        {
            db.Departments.Add(Department.Create(code, "Api department"));
            await db.SaveChangesAsync();
        }

        var client = await SignedInAsync(Roles.HRManager);

        var department = Assert.Single((await client.GetFromJsonAsync<DepartmentResponse[]>($"{Url}?search={code}&isActive=true"))!);
        Assert.Equal((code, "Api department", null, 0, true),
            (department.Code, department.Name, department.Manager, department.EmployeeCount, department.IsActive));
        Assert.Empty((await client.GetFromJsonAsync<DepartmentResponse[]>($"{Url}?search={code}&isActive=false"))!);
    }

    [DatabaseFact]
    public async Task InvalidFilter_IsRefusedAndNamed()
    {
        var client = await SignedInAsync(Roles.HRManager);

        var response = await client.GetAsync($"{Url}?isActive=maybe");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("isActive", (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors.Keys);
    }

    [DatabaseFact]
    public async Task Visitor_GetsAnAnswerInsteadOfTheSignInPage()
    {
        var response = await NewClient().GetAsync(Url);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(UserMessages.SignInRequired, (await response.Content.ReadFromJsonAsync<ProblemDetails>())!.Detail);
    }

    [DatabaseFact]
    public async Task UserWhoMustChangeThePassword_IsRefusedWithTheReason()
    {
        var client = await SignedInAsync(await AddUserAsync(Roles.HRManager, mustChangePassword: true));

        var response = await client.GetAsync(Url);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(UserMessages.PasswordChangeRequired, (await response.Content.ReadFromJsonAsync<ProblemDetails>())!.Detail);
    }

    [DatabaseTheory]
    [InlineData("/swagger/index.html")]
    [InlineData("/openapi/v1.json")]
    public async Task Documentation_ExistsOnlyInDevelopment(string url)
    {
        var client = await SignedInAsync(Roles.HRManager);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(url)).StatusCode);
    }
}
