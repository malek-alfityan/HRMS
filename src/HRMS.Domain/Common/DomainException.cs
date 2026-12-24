namespace HRMS.Domain.Common;

/// <summary>
/// Thrown when an operation would break a business rule, for example an end date before a start date.
/// The message is shown to the user as it is, so keep it clear, formal and free of technical details.
/// </summary>
public sealed class DomainException(string message) : Exception(message);
