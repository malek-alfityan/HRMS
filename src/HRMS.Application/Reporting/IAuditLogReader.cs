using HRMS.Application.Common;
using HRMS.Domain.Audit;

namespace HRMS.Application.Reporting;

public enum AuditRecordKind
{
    All,
    Employees,
    Attendance,
    Leave,
    Organization,
    Settings,

    /// <summary>Reports that someone downloaded.</summary>
    Exports,

    /// <summary>User accounts, sign-ins and refused pages.</summary>
    Accounts,
}

public sealed record AuditLogQuery
{
    public required ReportPeriod Period { get; init; }

    /// <summary>Part of the name or email of the person who did it.</summary>
    public string? DoneBy { get; init; }

    public AuditRecordKind Kind { get; init; }

    /// <summary>Null for both.</summary>
    public AuditOutcome? Outcome { get; init; }

    public int Page { get; init; } = 1;
}

/// <summary>
/// One changed field. Ids are already names and UTC times are company times; other values are as they were stored.
/// </summary>
/// <param name="IsHidden">The log knows that this private field changed, not what it contains.</param>
public sealed record AuditFieldChange(string Field, string? Old, string? New, bool IsHidden);

/// <param name="Actor">Who did it. Null when that is not known, or when the system did it: see Source.</param>
/// <param name="Record">The name of the record, or of the employee it belongs to. Null when there is none.</param>
/// <param name="ShowsValues">False when this user may see which fields changed, but not their values.</param>
public sealed record AuditEntry(
    int Id,
    DateTime OccurredAt,
    string? Actor,
    string Action,
    string EntityName,
    string? Record,
    AuditOutcome Outcome,
    AuditSource Source,
    string? RequestNumber,
    IReadOnlyList<AuditFieldChange> Changes,
    bool ShowsValues);

/// <summary>
/// Reads the audit log (FR-08). Entries and values that the user may not see are left out here, not on the page.
/// There is no method that changes an entry.
/// </summary>
public interface IAuditLogReader
{
    const int PageSize = 20;

    const int RecentCount = 5;

    /// <summary>Newest first.</summary>
    Task<PagedList<AuditEntry>> ListAsync(AuditLogQuery query, CancellationToken cancellationToken = default);

    /// <summary>Null when it does not exist or this user may not see it.</summary>
    Task<AuditEntry?> FindAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>The last changes to employees, leave, departments, positions and holidays; no attendance and no sign-ins.</summary>
    Task<IReadOnlyList<AuditEntry>> ListRecentHrActivityAsync(CancellationToken cancellationToken = default);
}
