namespace HRMS.Application.Organization;

/// <param name="EmployeeCount">Current employees; those whose service has ended are not counted.</param>
public sealed record DepartmentListItem(
    int Id, string Code, string Name, string? Manager, int EmployeeCount, int MaxLeavePercent, bool IsActive);

public sealed record DepartmentDetails(
    int Id, string Code, string NameEn, string? NameAr, string? Description, int MaxLeavePercent,
    int? ManagerEmployeeId, bool IsActive);

/// <summary>What the user types when adding or editing a department.</summary>
public sealed record DepartmentInput(
    string Code, string NameEn, string? NameAr, string? Description, int MaxLeavePercent);

public sealed record ManagerOption(int EmployeeId, string Name, string EmployeeNumber);

public sealed record DepartmentOption(int Id, string Name, bool IsActive);

/// <summary>Departments (FR-03). A broken rule throws DomainException with a message for the user.</summary>
public interface IDepartmentService
{
    /// <param name="search">Part of the code or the name; null shows all.</param>
    /// <param name="isActive">Null shows active and inactive departments.</param>
    Task<IReadOnlyList<DepartmentListItem>> ListAsync(string? search, bool? isActive, CancellationToken cancellationToken = default);

    /// <summary>All departments by name, for the lists where the user picks one.</summary>
    Task<IReadOnlyList<DepartmentOption>> ListOptionsAsync(CancellationToken cancellationToken = default);

    /// <returns>Null when there is no such department.</returns>
    Task<DepartmentDetails?> FindAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>The current employees of the department, the only ones who can manage it.</summary>
    Task<IReadOnlyList<ManagerOption>> ListManagerOptionsAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>A new department starts active and without a manager, because nobody works in it yet.</summary>
    Task CreateAsync(DepartmentInput input, CancellationToken cancellationToken = default);

    /// <returns>False when there is no such department.</returns>
    Task<bool> UpdateAsync(
        int id, DepartmentInput input, int? managerEmployeeId, bool isActive, CancellationToken cancellationToken = default);

    /// <summary>Only for a department added by mistake (docs/decisions/0001).</summary>
    /// <returns>False when there is no such department.</returns>
    Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default);
}
