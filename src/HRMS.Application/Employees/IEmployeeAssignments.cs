using HRMS.Domain.Employees;

namespace HRMS.Application.Employees;

/// <summary>Where an employee stands now. Every form that moves them or changes their status starts from it.</summary>
/// <param name="Since">First day of the current assignment.</param>
/// <param name="DirectReportCount">Current employees who report directly to this one.</param>
/// <param name="IsDepartmentManager">Whether this employee manages the department they work in.</param>
/// <param name="RowVersion">Which version of the record the user opened. Send it back when saving.</param>
public sealed record CurrentAssignment(
    string EmployeeNumber,
    string Name,
    int DepartmentId,
    string Department,
    int PositionId,
    string Position,
    int? ManagerEmployeeId,
    string? Manager,
    DateOnly Since,
    int DirectReportCount,
    bool IsDepartmentManager,
    EmploymentStatus Status,
    DateOnly? ContractEndDate,
    byte[] RowVersion);

/// <param name="ReportsManagerEmployeeId">
/// Needed only when an employee with direct reports moves to another department; see <see cref="Handover"/>.
/// </param>
public sealed record AssignmentChange(
    EmploymentChangeReason Reason,
    DateOnly EffectiveDate,
    int DepartmentId,
    int PositionId,
    int? ManagerEmployeeId,
    int? ReportsManagerEmployeeId);

/// <summary>
/// When a manager leaves a department, the user chooses who manages their direct reports from now on.
/// Null means the user has not chosen yet.
/// </summary>
public static class Handover
{
    /// <summary>Chosen on purpose: the reports have no direct manager for now.</summary>
    public const int NoManager = 0;
}

public sealed record ReportsManagerOption(int EmployeeId, string Name, string EmployeeNumber);

/// <summary>
/// Transfer, promotion and change of manager (UC-10). Every change adds a row to the employment history.
/// A broken rule throws DomainException with a message for the user.
/// </summary>
public interface IEmployeeAssignments
{
    /// <returns>Null when there is no such employee, or their service has ended.</returns>
    Task<CurrentAssignment?> FindCurrentAsync(int employeeId, CancellationToken cancellationToken = default);

    /// <summary>Who can take over the direct reports when this employee leaves the department.</summary>
    Task<IReadOnlyList<ReportsManagerOption>> ListReportsManagerOptionsAsync(int employeeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// When the employee leaves the department, it also stops having them as its manager, and their direct reports,
    /// who stay, get the chosen new manager. Everything is saved together or not at all.
    /// </summary>
    /// <returns>False when there is no such employee.</returns>
    Task<bool> ChangeAsync(
        int employeeId, AssignmentChange change, byte[] rowVersion, CancellationToken cancellationToken = default);
}
