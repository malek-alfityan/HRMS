using HRMS.Application.Common;

namespace HRMS.Application.LeaveManagement;

/// <summary>The search and filters of the balance list. One leave type and one year are shown at a time.</summary>
public sealed record LeaveBalanceQuery
{
    /// <summary>Employee number or name.</summary>
    public string? Search { get; init; }

    public int? DepartmentId { get; init; }

    /// <summary>Null, or a type without a balance, shows the first type.</summary>
    public int? LeaveTypeId { get; init; }

    /// <summary>Null shows the current year.</summary>
    public int? Year { get; init; }

    public int Page { get; init; } = 1;
}

public sealed record LeaveBalanceItem(
    string EmployeeNumber,
    string EmployeeName,
    string Department,
    decimal EntitledDays,
    decimal CarriedOverDays,
    decimal UsedDays,
    decimal RemainingDays);

public sealed record LeaveTypeOption(int Id, string Name);

/// <param name="Types">The types with a balance, to choose from.</param>
/// <param name="Years">The years to choose from, newest first.</param>
/// <param name="LeaveTypeId">The type shown; null when no type has a balance.</param>
public sealed record LeaveBalanceList(
    PagedList<LeaveBalanceItem> Balances,
    IReadOnlyList<LeaveTypeOption> Types,
    IReadOnlyList<int> Years,
    int? LeaveTypeId,
    int Year);

public sealed record OwnLeaveBalance(string LeaveType, decimal EntitledDays, decimal CarriedOverDays, decimal RemainingDays);

/// <summary>Reads leave balances.</summary>
public interface ILeaveBalances
{
    const int PageSize = 20;

    /// <summary>All employees, for the HR Manager. A page number past the end gives the last page.</summary>
    Task<LeaveBalanceList> ListAsync(LeaveBalanceQuery query, CancellationToken cancellationToken = default);

    /// <summary>The balances of the signed-in user for this year.</summary>
    Task<IReadOnlyList<OwnLeaveBalance>> ListOwnAsync(CancellationToken cancellationToken = default);
}
