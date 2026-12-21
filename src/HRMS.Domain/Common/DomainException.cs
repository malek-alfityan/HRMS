namespace HRMS.Domain.Common;

/// <summary>
/// Thrown when an operation would break a business rule, for example an end date before a start date.
/// </summary>
public sealed class DomainException(string message) : Exception(message);
