using HRMS.Application.Attendance;
using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>Work hours and weekend (UC-24). System Administrator only.</summary>
[Authorize(Policy = Permissions.ManageWorkSettings)]
public class WorkSettingsController(IWorkSettingsService settings, IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(WorkSettingsViewModel.From(await settings.GetAsync(cancellationToken)));

    [HttpPost]
    public async Task<IActionResult> Index(WorkSettingsViewModel model)
    {
        if (!ModelState.IsValid || !await TryRunAsync(() => settings.UpdateAsync(model.ToInput(), model.RowVersion)))
        {
            return View(model);
        }

        TempData["Success"] = UserMessages.WorkSettingsSaved;
        return RedirectToAction(nameof(Index));
    }
}
