namespace HRMS.Application.Employees.Contracts;

/// <summary>
/// Checks the signed-in user's relationship to one employee record, not only their role.
/// This is the protection against changing the id in the address to open someone else's record (IDOR).
/// </summary>
public interface IEmployeeAccess
{
    /// <returns>
    /// False when the record is outside the user's scope or does not exist. Answer 404 in both cases,
    /// so the user cannot find out which ids exist.
    /// </returns>
    Task<bool> CanViewAsync(int employeeId, CancellationToken cancellationToken = default);
}
