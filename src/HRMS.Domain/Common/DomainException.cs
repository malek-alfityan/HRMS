namespace HRMS.Domain.Common;

/// <summary>
/// Thrown when an operation would break a business rule, for example an end date before a start date.
/// The message is shown to the user as it is, so keep it clear, formal and free of technical details.
/// </summary>
/// <param name="field">The input the message is about, so a form can show it there. Null for the operation as a whole.</param>
public sealed class DomainException(string message, string? field = null) : Exception(message)
{
    public string? Field { get; } = field;
}
