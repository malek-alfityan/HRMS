namespace HRMS.Application.Common;

public enum UserErrorKind
{
    /// <summary>The request breaks a business rule.</summary>
    RuleViolation = 1,

    /// <summary>Someone else changed the record first.</summary>
    Conflict = 2,

    /// <summary>A value that must be unique is already used.</summary>
    Duplicate = 3,
}

/// <summary>A problem the user can understand and fix. The message is safe to show on screen.</summary>
/// <param name="Field">The input the message is about, or null for the form as a whole.</param>
public sealed record UserError(UserErrorKind Kind, string Message, string? Field = null);
