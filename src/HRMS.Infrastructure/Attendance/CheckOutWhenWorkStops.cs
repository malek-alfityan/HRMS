using HRMS.Application.Common;
using HRMS.Application.Employees.Contracts;
using HRMS.Domain.Attendance;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Attendance;

/// <summary>Someone who is suspended or leaves cannot sign in to check out, so the system does it at that moment.</summary>
internal sealed class CheckOutWhenWorkStops(HrmsDbContext db, MissingCheckOuts missingCheckOuts, CompanyClock clock)
    : IEmployeeChangeHandler
{
    public async Task BeforeSaveAsync(EmployeeChange change, CancellationToken cancellationToken)
    {
        if (change.Kind is not (EmployeeChangeKind.Suspended or EmployeeChangeKind.ServiceEnded))
        {
            return;
        }

        var open = await db.AttendanceSessions.SingleOrDefaultAsync(
            s => s.EmployeeId == change.EmployeeId && s.Status == AttendanceStatus.Open, cancellationToken);
        if (open is null)
        {
            return;
        }

        var utcNow = clock.UtcNow;

        if (open.WorkDate == DateOnly.FromDateTime(clock.ToCompanyTime(utcNow)))
        {
            open.CheckOut(utcNow);
        }
        else
        {
            // Left open on an earlier day: nobody knows when they went home, so HR corrects it.
            await missingCheckOuts.MarkAsync(open, cancellationToken);
        }
    }

    public Task AfterSaveAsync(EmployeeChange change, CancellationToken cancellationToken) => Task.CompletedTask;
}
