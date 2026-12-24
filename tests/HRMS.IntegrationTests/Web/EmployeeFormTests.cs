using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Organization;
using HRMS.IntegrationTests.Database;

namespace HRMS.IntegrationTests.Web;

/// <summary>Adding and editing an employee through the real forms, including the photo.</summary>
[Collection(DatabaseCollection.Name)]
public partial class EmployeeFormTests(TestDatabase database) : WebTest
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    [DatabaseFact]
    public async Task Officer_AddsAnEmployeeWithAPhoto_ThenEdits()
    {
        var client = await SignedInAsync(Roles.HROfficer);
        var fields = await NewEmployeeFieldsAsync();

        var added = await PostAsync(client, "/Employees/Create", fields, Png);
        var profileUrl = added.Headers.Location!.OriginalString;
        var profile = await HtmlAsync(await client.GetAsync(profileUrl));
        Assert.Contains(UserMessages.EmployeeAdded, profile);
        Assert.Contains("<h1>Sami Nasser</h1>", profile);
        Assert.Contains("1 January 2025", profile);

        var photo = await client.GetAsync(profileUrl.Replace("Details", "Photo"));
        Assert.Equal("image/png", photo.Content.Headers.ContentType!.MediaType);
        Assert.Equal("nosniff", photo.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal(Png, await photo.Content.ReadAsByteArrayAsync());

        var editUrl = profileUrl.Replace("Details", "Edit");
        fields["FirstNameEn"] = "Samir";
        fields["RemovePhoto"] = "true";
        var editPage = await HtmlAsync(await client.GetAsync(editUrl));
        Assert.Contains($"src=\"{profileUrl.Replace("Details", "Photo")}\"", editPage);
        fields["RowVersion"] = RowVersionPattern().Match(editPage).Groups[1].Value;
        await PostAsync(client, editUrl, fields);
        Assert.Contains("<h1>Samir Nasser</h1>", await client.GetStringAsync(profileUrl));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(profileUrl.Replace("Details", "Photo"))).StatusCode);

        // The same form again: its version is old now.
        fields["FirstNameEn"] = "Late";
        var conflict = await HtmlAsync(await PostAsync(client, editUrl, fields));
        Assert.Contains(UserMessages.RecordChangedByAnotherUser, conflict);
        Assert.Contains("value=\"Late\"", conflict);
        Assert.Contains("Reload the latest information", conflict);
    }

    [DatabaseFact]
    public async Task Problems_AppearNextToTheirField()
    {
        var client = await SignedInAsync(Roles.HRManager);

        var empty = await HtmlAsync(await PostAsync(client, "/Employees/Create", []));
        foreach (var message in new[]
                 {
                     "Please enter the English first name.", "Please enter the work email.", "Please enter the hire date.",
                     "Please choose a department.", "Please choose a position.",
                 })
        {
            Assert.Contains(message, empty);
        }

        var fields = await NewEmployeeFieldsAsync();
        Assert.Contains(UserMessages.PhotoNotSupported, await HtmlAsync(await PostAsync(client, "/Employees/Create", fields, "text"u8.ToArray())));

        fields["Phone"] = "call me";
        var html = await HtmlAsync(await PostAsync(client, "/Employees/Create", fields, Png));
        Assert.Contains("Please enter a valid phone number.", html);
        Assert.Contains("Please choose the photo again.", html);
        Assert.Contains("value=\"2025-01-01\"", html); // What was typed is kept, in the format a date field needs.
        Assert.Contains($"selected=\"selected\">Form position", html.Replace($"value=\"{fields["PositionId"]}\" ", string.Empty));
    }

    [DatabaseFact]
    public async Task AssignmentOptions_BelongToTheDepartment()
    {
        var client = await SignedInAsync(Roles.HROfficer);
        var fields = await NewEmployeeFieldsAsync();
        await PostAsync(client, "/Employees/Create", fields);

        var json = await client.GetStringAsync($"/Employees/AssignmentOptions?departmentId={fields["DepartmentId"]}");

        Assert.Contains($"{{\"id\":{fields["PositionId"]},\"text\":\"Form position\"}}", json);
        Assert.Contains("\"text\":\"Sami Nasser, EMP-", json);
    }

    [DatabaseTheory]
    [InlineData(Roles.Auditor)]
    [InlineData(Roles.DepartmentManager)]
    [InlineData(Roles.Employee)]
    public async Task OtherRoles_CannotAddOrEdit(string role)
    {
        var client = await SignedInAsync(role);

        foreach (var address in new[] { "/Employees/Create", "/Employees/Edit/1", "/Employees/AssignmentOptions?departmentId=1" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(address)).StatusCode);
        }

        var post = await PostFormAsync(client, "/Account/ChangePassword", "/Employees/Create", await NewEmployeeFieldsAsync());
        Assert.Equal(HttpStatusCode.Forbidden, post.StatusCode);
    }

    [DatabaseFact]
    public async Task Photo_IsHiddenFromPeopleWhoMayNotSeeTheEmployee()
    {
        var officer = await SignedInAsync(Roles.HROfficer);
        var added = await PostAsync(officer, "/Employees/Create", await NewEmployeeFieldsAsync(), Png);
        var photoUrl = added.Headers.Location!.OriginalString.Replace("Details", "Photo");

        Assert.Equal(HttpStatusCode.OK, (await officer.GetAsync(photoUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await (await SignedInAsync(Roles.Employee)).GetAsync(photoUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await NewClient().GetAsync(photoUrl)).StatusCode); // To the sign-in page.
    }

    private async Task<HttpClient> SignedInAsync(string role)
    {
        var user = await AddUserAsync(role);
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);
        return client;
    }

    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client, string url, Dictionary<string, string> fields, byte[]? photo = null)
    {
        using var form = new MultipartFormDataContent();
        var token = TokenPattern().Match(await client.GetStringAsync(url)).Groups[1].Value;
        form.Add(new StringContent(token), "__RequestVerificationToken");
        foreach (var (name, value) in fields)
        {
            form.Add(new StringContent(value), name);
        }

        if (photo is not null)
        {
            // Always claims to be a PNG: the server must look at the content.
            var file = new ByteArrayContent(photo);
            file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(file, "Photo", "../../photo.png");
        }

        return await client.PostAsync(url, form);
    }

    private async Task<Dictionary<string, string>> NewEmployeeFieldsAsync()
    {
        await using var db = database.CreateContext();
        var code = $"F{Guid.NewGuid():N}"[..12];
        var department = Department.Create(code, "Form department");
        db.Departments.Add(department);
        await db.SaveChangesAsync();
        var position = Position.Create(code, "Form position", departmentId: department.Id);
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        return new()
        {
            ["FirstNameEn"] = "Sami",
            ["LastNameEn"] = "Nasser",
            ["WorkEmail"] = $"{code}@test.local",
            ["HireDate"] = "2025-01-01",
            ["Status"] = "Probation",
            ["EmploymentType"] = "FullTime",
            ["DepartmentId"] = $"{department.Id}",
            ["PositionId"] = $"{position.Id}",
        };
    }

    [GeneratedRegex("name=\"RowVersion\" value=\"([^\"]+)\"")]
    private static partial Regex RowVersionPattern();

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex TokenPattern();
}
