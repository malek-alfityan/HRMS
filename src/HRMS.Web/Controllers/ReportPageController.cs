using System.Globalization;

using HRMS.Application.Audit.Contracts;
using HRMS.Application.Common;
using HRMS.Application.Reporting;
using HRMS.Domain.Audit;
using HRMS.Web.Models;

using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Controllers;

/// <summary>Base class for the reports: each one opens as a page, or with export=true downloads as a CSV file.</summary>
public abstract class ReportPageController(
    IAuditLogger auditLogger, ICurrentUser currentUser, IExceptionTranslator exceptionTranslator)
    : AppController(exceptionTranslator)
{
    /// <summary>As many rows as Excel opens under the titles. An export has no pages.</summary>
    protected const int EveryRow = 1_048_575;

    protected ICurrentUser CurrentUser => currentUser;

    protected static string FileDate(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    protected static string FileDates(ReportPeriod period) =>
        period.IsOneDay ? FileDate(period.From) : $"{FileDate(period.From)}-to-{FileDate(period.To)}";

    /// <param name="report">The title of the report, also used in the audit log.</param>
    /// <param name="dates">The end of the file name: the day or the period of the numbers.</param>
    protected async Task<IActionResult> CsvAsync<T>(
        string report, string dates, IEnumerable<T> rows, CsvColumn<T>[] columns, CancellationToken cancellationToken)
    {
        var file = CsvFile.Create(rows, columns);

        // Recorded first: data that leaves the system without a trace is worse than a trace without a download.
        await auditLogger.RecordAsync(
            "Report.Exported", "Report", report, currentUser.UserId, AuditOutcome.Success, cancellationToken: cancellationToken);

        return File(file, CsvFile.ContentType, $"{report.ToLowerInvariant().Replace(' ', '-')}-{dates}.csv");
    }
}
