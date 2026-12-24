namespace HRMS.Web.Models;

/// <param name="ReferenceNumber">Shown only for unexpected errors, so support can find the log entry.</param>
public sealed record ErrorViewModel(string Title, string Message, string? ReferenceNumber);
