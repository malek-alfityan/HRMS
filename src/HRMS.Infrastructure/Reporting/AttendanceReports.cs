using HRMS.Application.Common;
using HRMS.Application.Reporting;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Reporting;

/// <summary>
/// SQL Server counts, and the small result (one row for each employee) is sorted here: every number comes from a
/// different query, and the total needs all rows anyway.
/// </summary>
internal sealed class AttendanceReports(HrmsDbContext db, ReportScope scope, AttendanceSummary summary) : IAttendanceReport
{
    public async Task<AttendanceReport> CreateAsync(AttendanceReportQuery query, CancellationToken cancellationToken = default)
    {
        var (first, last) = query.Period;
        var employees = (await scope.EmployeesAsync(cancellationToken)).InDepartment(query.DepartmentId);
        var totals = await summary.CountAsync(employees, first, last, cancellationToken);

        var people = await (
            from employee in employees
            join department in db.Departments on employee.DepartmentId equals department.Id
            select new
            {
                employee.Id,
                employee.EmployeeNumber,
                Name = employee.FirstNameEn + " " + employee.LastNameEn,
                Department = department.NameEn,
                IsPartTime = employee.EmploymentType == EmploymentType.PartTime,
                IsEmployed = employee.HireDate <= last && (employee.EndDate == null || employee.EndDate >= first),
            })
            .ToListAsync(cancellationToken);

        var rows = people
            .Where(person => person.IsEmployed || totals.ContainsKey(person.Id))
            .Select(person => new AttendanceReportRow(
                person.EmployeeNumber,
                person.Name,
                person.Department,
                person.IsPartTime,
                totals.GetValueOrDefault(person.Id, AttendanceTotals.None)));

        const int pageSize = IAttendanceReport.PageSize;
        var sorted = Sort(rows, query)
            .ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.EmployeeNumber, StringComparer.Ordinal)
            .ToList();
        var page = Math.Clamp(query.Page, 1, PagedList<AttendanceReportRow>.PageCountFor(sorted.Count, pageSize));

        return new AttendanceReport(
            new PagedList<AttendanceReportRow>([.. sorted.Skip((page - 1) * pageSize).Take(pageSize)], sorted.Count, page, pageSize),
            AttendanceTotals.Sum(totals.Values));
    }

    private static IOrderedEnumerable<AttendanceReportRow> Sort(
        IEnumerable<AttendanceReportRow> rows, AttendanceReportQuery query)
    {
        return query.Sort switch
        {
            AttendanceReportSort.Department => By(row => row.Department, StringComparer.OrdinalIgnoreCase),
            AttendanceReportSort.Present => By(row => row.Totals.DaysPresent),
            AttendanceReportSort.Late => By(row => row.Totals.DaysLate),
            AttendanceReportSort.Absent => By(row => row.Totals.DaysAbsent),
            AttendanceReportSort.OnLeave => By(row => row.Totals.DaysOnLeave),
            AttendanceReportSort.Suspended => By(row => row.Totals.DaysSuspended),
            AttendanceReportSort.MissingCheckOuts => By(row => row.Totals.MissingCheckOuts),
            AttendanceReportSort.Hours => By(row => query.Period.IsOneDay ? row.Totals.Worked : row.Totals.Missing),
            _ => By(row => row.Name, StringComparer.OrdinalIgnoreCase),
        };

        IOrderedEnumerable<AttendanceReportRow> By<TKey>(Func<AttendanceReportRow, TKey> column, IComparer<TKey>? comparer = null) =>
            query.Descending ? rows.OrderByDescending(column, comparer) : rows.OrderBy(column, comparer);
    }
}
