using HRMS.Domain.Attendance;

namespace HRMS.Application.Attendance;

public sealed record WorkSettingsInput(
    TimeOnly WorkStart, TimeOnly WorkEnd, int LateGraceMinutes, int EarlyArrivalMinutes, WeekDays WeekendDays);

/// <param name="RowVersion">The version of the settings that the page was opened with.</param>
public sealed record WorkSettingsDetails(WorkSettingsInput Values, byte[] RowVersion);

/// <summary>Work hours and weekend (UC-24). A broken rule throws DomainException with a message for the user.</summary>
public interface IWorkSettingsService
{
    Task<WorkSettingsDetails> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>Fails with a conflict when someone else saved after <paramref name="rowVersion"/> was read.</summary>
    Task UpdateAsync(WorkSettingsInput input, byte[] rowVersion, CancellationToken cancellationToken = default);
}
