using HRMS.Application.Common;
using HRMS.Application.LeaveManagement;
using HRMS.Application.Organization;
using HRMS.Application.Reporting;

using static HRMS.Web.Localization.Texts;

namespace HRMS.Web.Models;

public sealed record DirectoryViewModel(
    PagedList<EmployeeReportRow> Employees,
    IReadOnlyList<DepartmentOption> Departments,
    IReadOnlyList<PositionListItem> Positions,
    DirectoryQuery Query);

public sealed record ByPositionViewModel(
    IReadOnlyList<PositionHeadcount> Positions, IReadOnlyList<DepartmentOption> Departments, int? DepartmentId);

public sealed record NewHiresViewModel(
    PagedList<EmployeeReportRow> Employees, IReadOnlyList<DepartmentOption> Departments, NewHiresQuery Query);

public sealed record AttendanceReportViewModel(
    AttendanceReport Report, IReadOnlyList<DepartmentOption> Departments, AttendanceReportQuery Query);

public sealed record LeaveRequestsViewModel(
    PagedList<LeaveReportRow> Requests,
    IReadOnlyList<DepartmentOption> Departments,
    IReadOnlyList<LeaveTypeListItem> LeaveTypes,
    LeaveRequestsQuery Query);

public sealed record LeaveSummaryViewModel(
    IReadOnlyList<LeaveSummaryRow> Rows,
    IReadOnlyList<DepartmentOption> Departments,
    ReportPeriod Period,
    int? DepartmentId,
    LeaveReportGroup Group)
{
    public LeaveSummaryRow Total { get; } = new(
        0,
        Group == LeaveReportGroup.Department ? T("All departments") : T("All leave types"),
        Rows.Sum(row => row.Approved),
        Rows.Sum(row => row.Rejected),
        Rows.Sum(row => row.Pending),
        Rows.Sum(row => row.Cancelled),
        Rows.Sum(row => row.DaysApproved));
}

/// <summary>The title of a table column that sorts the table when it is clicked.</summary>
/// <param name="Descending">Null when the table is not sorted by this column.</param>
public sealed record SortHeaderViewModel(string Title, bool? Descending, string Address, bool IsNumber = false);
