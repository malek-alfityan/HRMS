using HRMS.Application.Common;
using HRMS.Domain.Employees;

namespace HRMS.Application.Reporting;

public enum EmployeeReportSort
{
    Number,
    Name,
    Department,
    Position,
    HireDate,
    Status,
}

public enum DirectoryStatus
{
    /// <summary>Everyone whose service has not ended.</summary>
    Current,
    Active,
    Probation,

    /// <summary>Approved leave today, with any status.</summary>
    OnLeave,
    Suspended,
    Terminated,
    All,
}

/// <summary>What the user chose above the employee directory. The defaults are the report as it opens.</summary>
public sealed record DirectoryQuery
{
    public int? DepartmentId { get; init; }

    public int? PositionId { get; init; }

    public DirectoryStatus Status { get; init; }

    public EmploymentType? Type { get; init; }

    public EmployeeReportSort Sort { get; init; }

    public bool Descending { get; init; }

    public int Page { get; init; } = 1;
}

/// <summary>What the user chose above the new hires. Newest first, unless another order is chosen.</summary>
public sealed record NewHiresQuery
{
    public required DateOnly From { get; init; }

    public required DateOnly To { get; init; }

    public int? DepartmentId { get; init; }

    public EmployeeReportSort Sort { get; init; } = EmployeeReportSort.HireDate;

    public bool Descending { get; init; } = true;

    public int Page { get; init; } = 1;
}

/// <param name="IsOnLeave">Approved leave today.</param>
public sealed record EmployeeReportRow(
    int Id,
    string EmployeeNumber,
    string Name,
    string Department,
    string Position,
    string? Manager,
    string WorkEmail,
    EmploymentType Type,
    EmploymentStatus Status,
    bool IsOnLeave,
    DateOnly HireDate);

/// <summary>The active employees of one position in one department.</summary>
public sealed record PositionHeadcount(int DepartmentId, string Department, string Position, int Active, int Probation)
{
    public int Total => Active + Probation;
}

/// <summary>
/// The reports about employees (FR-07). They use the definitions of docs/decisions/0003 and show the same employees
/// as the dashboard: everyone for HR and the Auditor, the team for a department manager.
/// </summary>
public interface IEmployeeReports
{
    const int PageSize = 20;

    /// <summary>A page number past the end gives the last page.</summary>
    Task<PagedList<EmployeeReportRow>> ListDirectoryAsync(
        DirectoryQuery query, int pageSize = PageSize, CancellationToken cancellationToken = default);

    /// <summary>By department and then position, in alphabetical order.</summary>
    Task<IReadOnlyList<PositionHeadcount>> CountByPositionAsync(int? departmentId, CancellationToken cancellationToken = default);

    /// <summary>A page number past the end gives the last page.</summary>
    Task<PagedList<EmployeeReportRow>> ListNewHiresAsync(
        NewHiresQuery query, int pageSize = PageSize, CancellationToken cancellationToken = default);
}
