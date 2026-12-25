namespace HRMS.Application.LeaveManagement;

public sealed record LeaveTypeListItem(
    int Id, string Name, bool IsPaid, bool UsesBalance, int DaysPerYear, bool CountsTowardDepartmentLimit, int MaxPastDays, bool IsActive);

/// <summary>What the user types when adding or editing a leave type.</summary>
/// <param name="DefaultDaysPerYear">Ignored when the type has no balance.</param>
/// <param name="MaxPastDays">How many days in the past a request may start.</param>
/// <param name="DaysAfterLongService">Days per year after five years of service; null when they stay the same.</param>
/// <param name="IsProrated">New employees and employees on probation get the days of their months only.</param>
/// <param name="CarriesOver">Unused days move to the next year.</param>
public sealed record LeaveTypeInput(
    string NameEn,
    string? NameAr,
    bool IsPaid,
    bool UsesBalance,
    int DefaultDaysPerYear,
    bool CountsTowardDepartmentLimit,
    int MaxPastDays,
    int? DaysAfterLongService,
    bool IsProrated,
    bool CarriesOver);

/// <param name="IsUsed">There are requests or balances of this type, so it can be made inactive but not deleted.</param>
public sealed record LeaveTypeDetails(int Id, LeaveTypeInput Input, bool IsActive, bool IsUsed, byte[] RowVersion);

/// <summary>Leave types (UC-23). A broken rule throws DomainException with a message for the user.</summary>
public interface ILeaveTypeService
{
    /// <summary>Active types first.</summary>
    Task<IReadOnlyList<LeaveTypeListItem>> ListAsync(CancellationToken cancellationToken = default);

    /// <returns>Null when there is no such type.</returns>
    Task<LeaveTypeDetails?> FindAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>A new type starts active.</summary>
    Task CreateAsync(LeaveTypeInput input, CancellationToken cancellationToken = default);

    /// <summary>An inactive type is not offered in new requests. Requests already submitted continue.</summary>
    /// <returns>False when there is no such type.</returns>
    Task<bool> UpdateAsync(
        int id, LeaveTypeInput input, bool isActive, byte[] rowVersion, CancellationToken cancellationToken = default);

    /// <summary>Only for a type that was never used (docs/decisions/0001).</summary>
    /// <returns>False when there is no such type.</returns>
    Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default);
}
