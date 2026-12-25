using HRMS.Application.Attendance;
using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>Public holidays: list by year, add, rename, delete (UC-23). HR Manager only.</summary>
[Authorize(Policy = Permissions.ManageLeavePolicies)]
public class PublicHolidaysController(
    IPublicHolidayService holidays, CompanyClock clock, IExceptionTranslator exceptionTranslator)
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
