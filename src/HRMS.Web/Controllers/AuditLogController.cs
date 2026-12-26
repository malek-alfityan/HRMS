using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.Reporting;
using HRMS.Domain.Audit;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>Who did what, and when (FR-08). Only for reading: there is no page that changes or deletes an entry.</summary>
[Authorize(Policy = Permissions.ViewAuditLog)]
public class AuditLogController(
    IAuditLogReader auditLog,
    ICurrentUser currentUser,
    CompanyClock clock,
    IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    [HttpGet]
    public async Task<IActionResult> Index(
        DateOnly? from,
        DateOnly? to,
        string? doneBy,
        AuditRecordKind kind,
        AuditOutcome? outcome,
        CancellationToken cancellationToken,
        int page = 1)
    {
        var query = new AuditLogQuery
        {
            Period = ReportPeriod.Create(from, to, clock.Today),
            DoneBy = doneBy,
            Kind = kind,
            Outcome = outcome,
            Page = page,
        };

        return View(new AuditLogViewModel(
            await auditLog.ListAsync(query, cancellationToken),
            query,
            currentUser.HasPermission(Permissions.ViewAccountAudit)));
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        var entry = await auditLog.FindAsync(id, cancellationToken);
        return entry is null ? NotFound() : View(entry);
    }
}
