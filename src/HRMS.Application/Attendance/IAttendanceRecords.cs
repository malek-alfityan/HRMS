using HRMS.Application.Common;
using HRMS.Domain.Attendance;

namespace HRMS.Application.Attendance;

public enum AttendanceFilter
{
    All,
    Late,
    MissingCheckOut,
    Corrected,
    OutsideWorkHours,
}

/// <summary>The search and filters of the attendance list. Without dates it shows the last seven days.</summary>
public sealed record AttendanceQuery
{
    /// <summary>Employee number or name.</summary>
    public string? Search { get; init; }

    public int? DepartmentId { get; init; }

    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }

    public AttendanceFilter Show { get; init; }

    public int Page { get; init; } = 1;
}

/// <summary>One session, with its times in company time.</summary>
public record AttendanceRecord(
    int Id,
    string EmployeeNumber,
    string EmployeeName,
    string Department,
    DateOnly WorkDate,
    DateTime CheckIn,
    DateTime? CheckOut,
    TimeSpan Duration,
    AttendanceStatus Status,
    bool IsLate,
    bool IsOutsideWorkHours);

/// <param name="IsAddedLater">The employee did not check in; the whole session was entered afterwards.</param>
/// <param name="CanCorrect">This user may correct it now.</param>
public sealed record AttendanceDetails(
    AttendanceRecord Record, string? CorrectionReason, bool IsAddedLater, bool CanCorrect, byte[] RowVersion);

/// <summary>Reads attendance. Every user gets only the sessions of the employees they may see.</summary>
public interface IAttendanceRecords
{
    const int PageSize = 20;
    const int DefaultDays = 7;

    /// <summary>Newest first. A page number past the end gives the last page.</summary>
    Task<PagedList<AttendanceRecord>> ListAsync(AttendanceQuery query, CancellationToken cancellationToken = default);

    /// <returns>Null when there is no such session, or this user may not see it.</returns>
    Task<AttendanceDetails?> FindAsync(int id, CancellationToken cancellationToken = default);
}
