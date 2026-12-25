using HRMS.Application.Attendance;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Attendance;

/// <summary>The table has exactly one row, which the migrations create.</summary>
internal sealed class WorkSettingsService(HrmsDbContext db) : IWorkSettingsService
{
    public Task<WorkSettingsDetails> GetAsync(CancellationToken cancellationToken = default) =>
        db.WorkSettings
            .Select(s => new WorkSettingsDetails(
                new WorkSettingsInput(s.WorkStart, s.WorkEnd, s.LateGraceMinutes, s.EarlyArrivalMinutes, s.WeekendDays),
                EF.Property<byte[]>(s, EntityTypeBuilderExtensions.RowVersion)))
            .SingleAsync(cancellationToken);

    public async Task UpdateAsync(WorkSettingsInput input, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        var settings = await db.WorkSettings.SingleAsync(cancellationToken);

        // Compare with the version the user opened, not with the one read just now.
        db.Entry(settings).Property<byte[]>(EntityTypeBuilderExtensions.RowVersion).OriginalValue = rowVersion;

        settings.Update(input.WorkStart, input.WorkEnd, input.LateGraceMinutes, input.EarlyArrivalMinutes, input.WeekendDays);
        await db.SaveChangesAsync(cancellationToken);
    }
}
