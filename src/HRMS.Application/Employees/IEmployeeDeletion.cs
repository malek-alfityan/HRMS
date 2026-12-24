namespace HRMS.Application.Employees;

/// <param name="IsInTime">False when the record is too old to be deleted.</param>
/// <param name="WindowHours">How long after it was added a record can be deleted.</param>
public sealed record DeletionCandidate(string EmployeeNumber, string Name, bool IsInTime, int WindowHours, byte[] RowVersion);

/// <param name="DeletedAt">Company time.</param>
/// <param name="DeletedBy">The name of the user, or their sign-in email when the account has no employee record.</param>
public sealed record DeletedEmployee(
    int Id, string EmployeeNumber, string Name, string Department, DateTime DeletedAt, string? DeletedBy, byte[] RowVersion);

public enum RestoreResult
{
    NotFound,
    Restored,

    /// <summary>The previous direct manager has left the department or the company, so HR has to choose a new one.</summary>
    RestoredWithoutManager,
}

/// <summary>
/// Deleting an employee record that was added by mistake, and bringing it back (docs/decisions/0001).
/// Someone who leaves the company is not deleted; see <see cref="IEmployeeStatusChanges.EndServiceAsync"/>.
/// </summary>
public interface IEmployeeDeletion
{
    Task<DeletionCandidate?> FindCandidateAsync(int employeeId, CancellationToken cancellationToken = default);

    /// <returns>False when there is no such employee.</returns>
    Task<bool> DeleteAsync(int employeeId, byte[] rowVersion, CancellationToken cancellationToken = default);

    /// <summary>The latest first. Only mistakes are deleted, so the list stays short and has no pages.</summary>
    Task<IReadOnlyList<DeletedEmployee>> ListDeletedAsync(CancellationToken cancellationToken = default);

    Task<RestoreResult> RestoreAsync(int employeeId, byte[] rowVersion, CancellationToken cancellationToken = default);
}
