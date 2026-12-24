namespace HRMS.Application.Organization;

/// <param name="Department">Null when the position can be used in any department.</param>
public sealed record PositionListItem(int Id, string Code, string Title, string? Grade, string? Department, bool IsActive);

public sealed record PositionDetails(
    int Id, string Code, string TitleEn, string? TitleAr, string? Description, string? Grade, int? DepartmentId, bool IsActive);

/// <summary>What the user types when adding or editing a position.</summary>
/// <param name="DepartmentId">Null when the position can be used in any department.</param>
public sealed record PositionInput(
    string Code, string TitleEn, string? TitleAr, string? Description, string? Grade, int? DepartmentId);

public sealed record PositionOption(int Id, string Title);

/// <summary>Job positions (FR-04). A broken rule throws DomainException with a message for the user.</summary>
public interface IPositionService
{
    /// <param name="search">Part of the code or the title; null shows all.</param>
    /// <param name="departmentId">Only the positions of this department; null shows all.</param>
    /// <param name="isActive">Null shows active and inactive positions.</param>
    Task<IReadOnlyList<PositionListItem>> ListAsync(
        string? search, int? departmentId, bool? isActive, CancellationToken cancellationToken = default);

    /// <summary>The active positions that an employee of this department can be given.</summary>
    Task<IReadOnlyList<PositionOption>> ListOptionsAsync(int departmentId, CancellationToken cancellationToken = default);

    /// <returns>Null when there is no such position.</returns>
    Task<PositionDetails?> FindAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>A new position starts active.</summary>
    Task CreateAsync(PositionInput input, CancellationToken cancellationToken = default);

    /// <summary>
    /// An inactive position cannot be given to anyone new. The employees who hold it keep it,
    /// so a title can be phased out gradually.
    /// </summary>
    /// <returns>False when there is no such position.</returns>
    Task<bool> UpdateAsync(int id, PositionInput input, bool isActive, CancellationToken cancellationToken = default);

    /// <summary>Only for a position added by mistake (docs/decisions/0001).</summary>
    /// <returns>False when there is no such position.</returns>
    Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default);
}
