namespace HRMS.Application.Employees.Contracts;

/// <summary>The main facts about one employee, with names instead of ids, ready to show.</summary>
public sealed record EmployeeSummary(
    string EmployeeNumber,
    string FirstName,
    string LastName,
    string Department,
    string Position,
    string? Manager,
    DateOnly HireDate)
{
    public string FullName => $"{FirstName} {LastName}";
}

public interface IEmployeeSummaries
{
    /// <returns>The employee who owns this login account, or null (the Admin and the Auditor may have no employee record).</returns>
    Task<EmployeeSummary?> FindByUserIdAsync(string userId, CancellationToken cancellationToken = default);

    /// <returns>The id of the employee who owns this account and works now; null when there is none, or they are suspended or have left.</returns>
    Task<int?> FindWorkingEmployeeIdAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// True when the account belongs to an employee who is suspended, has left, or was deleted.
    /// The employee record decides, so there is no second switch that could be forgotten.
    /// </summary>
    Task<bool> IsSignInBlockedAsync(string userId, CancellationToken cancellationToken = default);
}
