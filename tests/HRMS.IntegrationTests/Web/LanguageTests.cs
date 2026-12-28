using System.Net;
using System.Text;

using HRMS.Application.Identity.Contracts;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Web;

/// <summary>The language button, the Arabic pages and the language of a report file.</summary>
[Collection(DatabaseCollection.Name)]
public class LanguageTests(TestDatabase database) : WebTest
{
    private const string LoginUrl = "/Account/Login";

    [DatabaseFact]
    public async Task FirstVisit_IsInEnglish_WhateverTheBrowserAsksFor()
    {
        var client = NewClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("ar-JO");

        var page = await HtmlAsync(await client.GetAsync(LoginUrl));

        Assert.Contains("<html lang=\"en\" dir=\"ltr\">", page);
        Assert.Contains("/bootstrap.min.css", page);
        Assert.Contains("<h1>Sign in</h1>", page);
    }

    [DatabaseFact]
    public async Task Button_ChangesTheLanguage_ReturnsToThePage_AndRemembersTheChoice()
    {
        var client = NewClient();
        var response = await ChooseAsync(client, "ar", "/Account/Login?ReturnUrl=%2FEmployees");

        Assert.Equal("/Account/Login?ReturnUrl=%2FEmployees", response.Headers.Location?.OriginalString);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value => value.StartsWith(".AspNetCore.Culture="));
        Assert.Contains("max-age=31536000", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("httponly", cookie);

        var page = await HtmlAsync(await client.GetAsync(LoginUrl));
        Assert.Contains("<html lang=\"ar\" dir=\"rtl\">", page);
        Assert.Contains("/bootstrap.rtl.min.css", page);
        Assert.Contains("<h1>تسجيل الدخول</h1>", page);
        Assert.Contains("data-val-required=\"يرجى إدخال كلمة المرور.\"", page); // Also what the browser checks.

        await ChooseAsync(client, "en", LoginUrl);
        Assert.Contains("<h1>Sign in</h1>", await HtmlAsync(await client.GetAsync(LoginUrl)));
    }

    [DatabaseTheory]
    [InlineData("ar", "https://example.com/")]
    [InlineData("ar", "//example.com/")]
    [InlineData("xx", "")]
    public async Task Button_AcceptsOnlyOurLanguagesAndAddresses(string language, string returnUrl)
    {
        var client = NewClient();
        var response = await ChooseAsync(client, language, returnUrl);

        Assert.Equal("/", response.Headers.Location?.OriginalString);
        Assert.Contains(language == "ar" ? "dir=\"rtl\"" : "dir=\"ltr\"", await HtmlAsync(await client.GetAsync(LoginUrl)));
    }

    [DatabaseFact]
    public async Task ArabicPage_TranslatesTheWords_AndKeepsNamesAndDates()
    {
        var home = await database.AddHomeAsync();
        var id = await database.AddEmployeeAsync(home, firstName: "Salma");
        var client = await SignedInAsync(Roles.HRManager);
        await ChooseAsync(client, "ar", "/");

        var page = await HtmlAsync(await client.GetAsync($"/Employees/Details/{id}"));

        Assert.Contains("<dt>تاريخ التعيين</dt>", page);
        Assert.Contains("Salma User", page);
        Assert.Matches(@"<dd>\d{2}/\d{2}/\d{4}</dd>", page);
    }

    [DatabaseFact]
    public async Task ArabicForm_ReadsNumbersAsBefore_AndShowsItsMessagesInArabic()
    {
        var client = await SignedInAsync(Roles.HRManager);
        await ChooseAsync(client, "ar", "/");
        var code = $"D{Guid.NewGuid():N}"[..10];

        Dictionary<string, string> Form(string percent) => new()
        {
            ["Code"] = code, ["NameEn"] = "Arabic form", ["MaxLeavePercent"] = percent,
        };

        Assert.Contains("يجب أن تكون النسبة بين 1 و100.", await HtmlAsync(await PostFormAsync(client, "/Departments/Create", "/Departments/Create", Form("101"))));

        var saved = await PostFormAsync(client, "/Departments/Create", "/Departments/Create", Form("25"));
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.Contains("تمت إضافة القسم.", await HtmlAsync(await client.GetAsync("/Departments")));

        // A rule of the Application, which knows no languages.
        Assert.Contains("هذا الرمز مستخدم لقسم آخر.", await HtmlAsync(await PostFormAsync(client, "/Departments/Create", "/Departments/Create", Form("25"))));
    }

    [DatabaseFact]
    public async Task ErrorPage_IsInTheLanguageOfTheUser()
    {
        var client = await SignedInAsync(Roles.Employee);
        await ChooseAsync(client, "ar", "/");

        Assert.Contains("الصفحة غير موجودة", await HtmlAsync(await client.GetAsync("/nothing-here")));
        Assert.Contains("الوصول مرفوض", await HtmlAsync(await client.GetAsync("/Users")));
    }

    [DatabaseTheory]
    [InlineData("ar", "en", "Number,Name", "Active")]
    [InlineData("en", "ar", "الرقم,الاسم", "نشط")]
    public async Task ReportFile_HasItsOwnLanguage(string site, string file, string titles, string status)
    {
        var home = await database.AddHomeAsync();
        await database.AddEmployeeAsync(home, firstName: "Salma");
        var client = await SignedInAsync(Roles.HRManager);
        await ChooseAsync(client, site, "/");

        var text = Encoding.UTF8.GetString(
            await client.GetByteArrayAsync($"/Reports/Directory?departmentId={home.DepartmentId}&export=true&language={file}"));

        Assert.StartsWith($"\uFEFF{titles}", text);
        Assert.Contains("Salma User", text);
        Assert.Contains($",{status},", text);

        // The site itself stays as it was.
        Assert.Contains($"<html lang=\"{site}\"", await HtmlAsync(await client.GetAsync("/Reports")));
    }

    [DatabaseTheory]
    [InlineData("احمد")]
    [InlineData("أحمد")]
    [InlineData("فاطمه")]
    [InlineData("ليلي")]
    public async Task Search_FindsArabicNames_HoweverTheyAreWritten(string search)
    {
        var home = await database.AddHomeAsync();
        var id = await database.AddEmployeeAsync(home, firstName: "Arabic");
        await using (var db = database.CreateContext())
        {
            await db.Employees.Where(e => e.Id == id).ExecuteUpdateAsync(set => set
                .SetProperty(e => e.FirstNameAr, "أحمد فاطمة")
                .SetProperty(e => e.LastNameAr, "ليلى"));
        }

        var client = await SignedInAsync(Roles.HRManager);
        var page = await HtmlAsync(await client.GetAsync($"/Employees?departmentId={home.DepartmentId}&search={Uri.EscapeDataString(search)}"));

        Assert.Contains("Arabic User", page);
    }

    // A signed-in user presses it on the home page ("/"), a visitor on the sign-in page.
    private static Task<HttpResponseMessage> ChooseAsync(HttpClient client, string language, string returnUrl) =>
        PostFormAsync(client, returnUrl == "/" ? "/" : LoginUrl, "/Language/Change", new() { ["language"] = language, ["returnUrl"] = returnUrl });
}
