using HRMS.Application.Attendance;
using HRMS.Application.Attendance.Contracts;
using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Web.Localization;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>Public holidays: list by year, add, add from the suggestions of a service, rename, delete (UC-23). HR Manager only.</summary>
[Authorize(Policy = Permissions.ManageLeavePolicies)]
public class PublicHolidaysController(
    IPublicHolidayService holidays,
    IHolidaySuggestions suggestions,
    IWorkCalendar calendar,
    CompanyClock clock,
    IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    [HttpGet]
    public async Task<IActionResult> Index(int? year, CancellationToken cancellationToken)
    {
        var chosenYear = year ?? clock.Today.Year;

        return View(new HolidayListViewModel(
            chosenYear,
            await holidays.ListYearsAsync(cancellationToken),
            await holidays.ListAsync(chosenYear, cancellationToken)));
    }

    [HttpGet]
    public IActionResult Create() => View(new HolidayCreateViewModel());

    [HttpPost]
    public async Task<IActionResult> Create(HolidayCreateViewModel model)
    {
        if (!ModelState.IsValid || !await TryRunAsync(() => holidays.AddAsync(model.ToInput())))
        {
            return View(model);
        }

        return BackToList(model.From!.Value.Year, UserMessages.HolidayAdded);
    }

    /// <summary>Asks the holiday service. For this year and the next one only: every question counts toward its monthly limit.</summary>
    [HttpGet]
    public async Task<IActionResult> Suggested(int? year, int? month, CancellationToken cancellationToken)
    {
        var model = new HolidaySuggestionsViewModel
        {
            Year = year == clock.Today.Year + 1 ? year.Value : clock.Today.Year,
            Month = month,
        };

        await TryRunAsync(async () => model.Holidays =
        [
            .. (await suggestions.ListAsync(model.Year, cancellationToken))
                .Select(h => new HolidaySuggestionViewModel { Date = h.Date, Name = h.Name, IsEstimated = h.IsEstimated }),
        ]);

        return await SuggestedViewAsync(model);
    }

    [HttpPost]
    public async Task<IActionResult> Suggested(HolidaySuggestionsViewModel model)
    {
        var chosen = model.Chosen;
        if (chosen.Count == 0)
        {
            ModelState.AddModelError(string.Empty, Texts.T(UserMessages.HolidayNotChosen));
        }

        if (!ModelState.IsValid || !await TryRunAsync(() => holidays.AddSuggestedAsync(chosen)))
        {
            return await SuggestedViewAsync(model);
        }

        return BackToList(chosen[0].Date.Year, UserMessages.HolidaysAdded(chosen.Count));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken) =>
        await holidays.FindAsync(id, cancellationToken) is { } holiday
            ? EditForm(holiday, new HolidayNameViewModel { NameEn = holiday.NameEn, NameAr = holiday.NameAr })
            : NotFound();

    [HttpPost]
    public async Task<IActionResult> Edit(int id, HolidayNameViewModel model)
    {
        if (await holidays.FindAsync(id, HttpContext.RequestAborted) is not { } holiday)
        {
            return NotFound();
        }

        var isFound = true;

        if (!ModelState.IsValid || !await TryRunAsync(async () =>
                isFound = await holidays.RenameAsync(id, model.NameEn, model.NameAr)))
        {
            return EditForm(holiday, model);
        }

        return isFound ? BackToList(holiday.Date.Year, UserMessages.HolidaySaved) : NotFound();
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken) =>
        await holidays.FindAsync(id, cancellationToken) is { } holiday ? View(holiday) : NotFound();

    [HttpPost]
    [ActionName(nameof(Delete))]
    public async Task<IActionResult> ConfirmDelete(int id)
    {
        if (await holidays.FindAsync(id, HttpContext.RequestAborted) is not { } holiday)
        {
            return NotFound();
        }

        var isFound = true;

        if (!await TryRunAsync(async () => isFound = await holidays.DeleteAsync(id)))
        {
            return View(holiday);
        }

        return isFound ? BackToList(holiday.Date.Year, UserMessages.HolidayDeleted) : NotFound();
    }

    private async Task<IActionResult> SuggestedViewAsync(HolidaySuggestionsViewModel model)
    {
        var added = (await holidays.ListAsync(model.Year, HttpContext.RequestAborted)).Select(h => h.Date).ToHashSet();
        var workingDays = await calendar.ListWorkingDaysAsync(
            new DateOnly(model.Year, 1, 1), new DateOnly(model.Year, 12, 31), HttpContext.RequestAborted);

        ViewData["Years"] = new[] { clock.Today.Year, clock.Today.Year + 1 };
        ViewData["Added"] = added;
        ViewData["Weekend"] = model.Holidays.Select(h => h.Date).Except(workingDays).Except(added).ToHashSet();
        return View(nameof(Suggested), model);
    }

    private ViewResult EditForm(HolidayItem holiday, HolidayNameViewModel model)
    {
        ViewData["Date"] = holiday.Date;
        return View(nameof(Edit), model);
    }

    private RedirectToActionResult BackToList(int year, string message)
    {
        TempData["Success"] = message;
        return RedirectToAction(nameof(Index), new { year });
    }
}
