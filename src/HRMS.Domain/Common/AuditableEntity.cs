namespace HRMS.Domain.Common;

/// <summary>
/// An entity that records who created and last updated it, and when.
/// Infrastructure fills these values when saving, so the setters are private.
/// </summary>
public abstract class AuditableEntity : Entity
{
    public DateTime CreatedAtUtc { get; private set; }

    public string? CreatedByUserId { get; private set; }

    public DateTime? UpdatedAtUtc { get; private set; }

    public string? UpdatedByUserId { get; private set; }
}
