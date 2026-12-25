using HRMS.Application.Attendance;
using HRMS.Application.Common;
using HRMS.Domain.Attendance;
using HRMS.Infrastructure.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Attendance;

internal sealed class AttendanceRecords(HrmsDbContext db, EmployeeAccess access, CorrectionScope corrections, CompanyClock clock)
    : IAttendanceRecords
{
    public async Task<PagedList<AttendanceRecord>> ListAsync(AttendanceQuery query, CancellationToken cancellationToken = default)
    {
        const int pageSize = IAttendanceRecords.PageSize;
        var rows = Filter(await RowsAsync(cancellationToken), query);
        var totalCount = await rows.CountAsync(cancellationToken);
        var page = Math.Clamp(query.Page, 1, PagedList<AttendanceRecord>.PageCountFor(totalCount, pageSize));

        var items = await rows
            .OrderByDescending(row => row.Session.WorkDate)
            .ThenByDescending(row => row.Session.CheckInUtc)
            .ThenBy(row => row.Session.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedList<AttendanceRecord>([.. items.Select(ToRecord)], totalCount, page, pageSize);
    }

    public async Task<AttendanceDetails?> FindAsync(int id, CancellationToken cancellationToken = default)
    {
        var rows = await RowsAsync(cancellationToken);
        var found = await rows
            .Where(row => row.Session.Id == id)
            .Select(row => new { Row = row, RowVersion = EF.Property<byte[]>(row.Session, EntityTypeBuilderExtensions.RowVersion) })
            .SingleOrDefaultAsync(cancellationToken);

        if (found is null)
        {
            return null;
        }

        var session = found.Row.Session;

        return new AttendanceDetails(
            ToRecord(found.Row),
            session.CorrectionReason,
            session.Source == AttendanceSource.HR,
            !AttendanceCorrections.IsInProgress(session, clock.Today)
                && await corrections.IncludesAsync(session.EmployeeId, cancellationToken),
            found.RowVersion);
    }

    private async Task<IQueryable<Row>> RowsAsync(CancellationToken cancellationToken) =>
        from session in db.AttendanceSessions.AsNoTracking()
        join employee in await access.VisibleEmployeesAsync(cancellationToken) on session.EmployeeId equals employee.Id
        join department in db.Departments on employee.DepartmentId equals department.Id
        select new Row
        {
            Session = session,
            EmployeeNumber = employee.EmployeeNumber,
            EmployeeName = employee.FirstNameEn + " " + employee.LastNameEn,
            EmployeeNameAr = employee.FirstNameAr + " " + employee.LastNameAr,
            DepartmentId = department.Id,
            Department = department.NameEn,
        };

    private static IQueryable<Row> Filter(IQueryable<Row> rows, AttendanceQuery query)
    {
        if (query.From is not null)
        {
            rows = rows.Where(row => row.Session.WorkDate >= query.From);
        }

        if (query.To is not null)
        {
            rows = rows.Where(row => row.Session.WorkDate <= query.To);
        }

        if (query.DepartmentId is not null)
        {
            rows = rows.Where(row => row.DepartmentId == query.DepartmentId);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var text = query.Search.Trim();
            rows = rows.Where(row =>
                row.EmployeeNumber.Contains(text) || row.EmployeeName.Contains(text) || row.EmployeeNameAr.Contains(text));
        }

        return query.Show switch
        {
            AttendanceFilter.Late => rows.Where(row => row.Session.IsLate),
            AttendanceFilter.MissingCheckOut => rows.Where(row => row.Session.Status == AttendanceStatus.MissingCheckOut),
            AttendanceFilter.Corrected => rows.Where(row => row.Session.Status == AttendanceStatus.Corrected),
            AttendanceFilter.OutsideWorkHours => rows.Where(row => row.Session.IsOutsideWorkHours),
            _ => rows,
        };
    }

    private AttendanceRecord ToRecord(Row row) => new(
        row.Session.Id,
        row.EmployeeNumber,
        row.EmployeeName,
        row.Department,
        row.Session.WorkDate,
        clock.ToCompanyTime(row.Session.CheckInUtc),
        row.Session.CheckOutUtc is { } checkOut ? clock.ToCompanyTime(checkOut) : null,
        row.Session.Duration,
        row.Session.Status,
        row.Session.IsLate,
        row.Session.IsOutsideWorkHours);

    private sealed class Row
    {
        public required AttendanceSession Session { get; init; }

        public required string EmployeeNumber { get; init; }

        public required string EmployeeName { get; init; }

        public required string EmployeeNameAr { get; init; }

        public required int DepartmentId { get; init; }

        public required string Department { get; init; }
    }
}
