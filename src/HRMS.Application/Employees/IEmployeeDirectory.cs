using HRMS.Application.Common;
using HRMS.Domain.Employees;

namespace HRMS.Application.Employees;

public enum EmployeeSort
{
    Number,
    Name,
    Department,
    Position,
    Status,
    HireDate,
}

public enum EmployeeStatusFilter
{
    /// <summary>Everyone whose service has not ended. The normal list shows only them (FR-02).</summary>
    Current,
    Active,
    Probation,
    Suspended,
    Terminated,
    All,
}

/// <summary>What the user chose above the employee list. The defaults are the list as it opens.</summary>
public sealed record EmployeeQuery
{
    /// <summary>Part of the number, the name (English or Arabic) or the work email.</summary>
    public string? Search { get; init; }

    public int? DepartmentId { get; init; }

    public EmployeeStatusFilter Status { get; init; }

    public EmployeeSort Sort { get; init; }

    public bool Descending { get; init; }

    public int Page { get; init; } = 1;
}

public sealed record EmployeeListItem(
    int Id, string EmployeeNumber, string Name, string Department, string Position, EmploymentStatus Status, DateOnly HireDate);

/// <summary>The full record of one employee, with names instead of ids.</summary>
/// <param name="SuspensionReason">Only for HR and the Auditor; null for everyone else. The same for the planned last day and the two termination values.</param>
/// <param name="RowVersion">Which version of the record this is. Send it back when saving.</param>
public sealed record EmployeeProfile(
    int Id,
    string EmployeeNumber,
    string FirstName,
    string LastName,
    string? FirstNameAr,
    string? LastNameAr,
    string WorkEmail,
    string? Phone,
    string? WorkLocation,
    string Department,
    string Position,
    string? Manager,
    EmploymentStatus Status,
    EmploymentType EmploymentType,
    DateOnly HireDate,
    DateOnly? ContractEndDate,
    DateOnly? EndDate,
    string? SuspensionReason,
    DateOnly? SuspendedUntil,
    TerminationReason? TerminationReason,
    string? TerminationNote,
    bool HasPhoto,
    byte[] RowVersion)
{
    public IReadOnlyList<EmploymentPeriod> History { get; init; } = [];
}

/// <param name="To">Null while the period is current.</param>
public sealed record EmploymentPeriod(
    EmploymentChangeReason Change, string Department, string Position, string? Manager, DateOnly From, DateOnly? To);

/// <summary>Finding and reading employee records (FR-02). Everything here is limited to what the signed-in user may see.</summary>
public interface IEmployeeDirectory
{
    const int PageSize = 10;

    /// <summary>A page number past the end gives the last page.</summary>
    Task<PagedList<EmployeeListItem>> ListAsync(
        EmployeeQuery query, int pageSize = PageSize, CancellationToken cancellationToken = default);

    /// <returns>Null when there is no such employee or the user may not see them. Answer 404 in both cases.</returns>
    Task<EmployeeProfile?> FindAsync(int id, CancellationToken cancellationToken = default);

    /// <returns>The signed-in user's own record, or null when the account has no employee record.</returns>
    Task<EmployeeProfile?> FindOwnAsync(CancellationToken cancellationToken = default);
}
