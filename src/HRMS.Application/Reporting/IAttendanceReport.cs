using HRMS.Application.Common;

namespace HRMS.Application.Reporting;

public enum AttendanceReportSort
{
    Name,
    Department,
    Present,
    Late,
    Absent,
    OnLeave,
    Suspended,
    MissingCheckOuts,

    /// <summary>The hours that the report shows: worked on one day, missing in a longer period.</summary>
    Hours,
}

/// <summary>What the user chose above the attendance summary.</summary>
public sealed record AttendanceReportQuery
{
    public required ReportPeriod Period { get; init; }

    public int? DepartmentId { get; init; }

    public AttendanceReportSort Sort { get; init; }

    public bool Descending { get; init; }

    public int Page { get; init; } = 1;
}

/// <param name="IsPartTime">Their work hours are not in the system, so nobody knows how many are missing.</param>
public sealed record AttendanceReportRow(string EmployeeNumber, string Name, string Department, bool IsPartTime, AttendanceTotals Totals);

/// <param name="Totals">Of all employees of the report, not only of this page.</param>
public sealed record AttendanceReport(PagedList<AttendanceReportRow> Employees, AttendanceTotals Totals);

/// <summary>
/// The attendance summary (FR-07): the numbers of the dashboard for each employee. It lists everyone who was employed on
/// a day of the period, also when they left later, so the rows add up to the total.
/// </summary>
public interface IAttendanceReport
{
    const int PageSize = 20;

    /// <summary>A page number past the end gives the last page.</summary>
    Task<AttendanceReport> CreateAsync(
        AttendanceReportQuery query, int pageSize = PageSize, CancellationToken cancellationToken = default);
}
