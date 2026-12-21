namespace HRMS.Domain.Common;

/// <summary>
/// Marks an entity that is hidden instead of removed when deleted (FR-09).
/// Infrastructure fills these values and hides deleted rows from normal queries.
/// </summary>
public interface ISoftDeletable
{
    bool IsDeleted { get; }

    DateTime? DeletedAtUtc { get; }

    string? DeletedByUserId { get; }
}
