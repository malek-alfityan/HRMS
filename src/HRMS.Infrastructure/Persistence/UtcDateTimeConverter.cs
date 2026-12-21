using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace HRMS.Infrastructure.Persistence;

/// <summary>
/// Every DateTime in this system is UTC. SQL Server does not store the kind, so values read back
/// would be "Unspecified"; this converter marks them as UTC again.
/// </summary>
internal sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    value => value,
    value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
