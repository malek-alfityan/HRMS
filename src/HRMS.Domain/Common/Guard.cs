namespace HRMS.Domain.Common;

/// <summary>
/// Small checks shared by the entities, so every text field is validated the same way.
/// </summary>
internal static class Guard
{
    /// <summary>Trims the value and rejects it when it is empty or longer than maxLength.</summary>
    public static string Required(string? value, int maxLength, string fieldName)
    {
        var trimmed = value?.Trim();

        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException($"{fieldName} is required.");
        }

        return MaxLength(trimmed, maxLength, fieldName);
    }

    /// <summary>Trims the value, turns an empty value into null, and rejects it when it is too long.</summary>
    public static string? Optional(string? value, int maxLength, string fieldName)
    {
        var trimmed = value?.Trim();

        return string.IsNullOrEmpty(trimmed) ? null : MaxLength(trimmed, maxLength, fieldName);
    }

    /// <summary>Rejects an id that cannot point to a saved row.</summary>
    public static int ValidId(int id, string fieldName) =>
        id > 0 ? id : throw new DomainException($"{fieldName} must point to an existing record.");

    /// <summary>Rejects a time that is not marked as UTC, so local and UTC times are never mixed.</summary>
    public static DateTime Utc(DateTime value, string fieldName) =>
        value.Kind == DateTimeKind.Utc ? value : throw new DomainException($"{fieldName} must be in UTC.");

    private static string MaxLength(string value, int maxLength, string fieldName) =>
        value.Length <= maxLength
            ? value
            : throw new DomainException($"{fieldName} must be {maxLength} characters or fewer.");
}
