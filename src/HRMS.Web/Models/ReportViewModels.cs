using HRMS.Application.Common;
using HRMS.Application.Organization;
using HRMS.Application.Reporting;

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

/// <summary>The title of a table column that sorts the table when it is clicked.</summary>
/// <param name="Descending">Null when the table is not sorted by this column.</param>
public sealed record SortHeaderViewModel(string Title, bool? Descending, string Address, bool IsNumber = false);
