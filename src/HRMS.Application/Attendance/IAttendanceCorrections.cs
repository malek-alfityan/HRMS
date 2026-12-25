namespace HRMS.Application.Attendance;

public sealed record CorrectableEmployee(int Id, string EmployeeNumber, string Name);

/// <param name="CheckIn">Company time. Both times are on the work day of the session.</param>
public sealed record CorrectionInput(TimeOnly CheckIn, TimeOnly CheckOut, string Reason);

/// <summary>
/// Fixing attendance (UC-16). HR corrects everyone except HR users, whose direct manager corrects theirs.
/// Nobody corrects their own.
/// </summary>
public interface IAttendanceCorrections
{
    /// <summary>The current employees whose attendance this user may correct.</summary>
    Task<IReadOnlyList<CorrectableEmployee>> ListEmployeesAsync(CancellationToken cancellationToken = default);

    /// <returns>False when there is no such session, or this user may not correct it.</returns>
    Task<bool> CorrectAsync(int sessionId, CorrectionInput input, byte[] rowVersion, CancellationToken cancellationToken = default);

    /// <summary>Adds a session the employee forgot.</summary>
    /// <returns>The id of the new session.</returns>
    Task<int> AddAsync(int employeeId, DateOnly workDate, CorrectionInput input, CancellationToken cancellationToken = default);
}
