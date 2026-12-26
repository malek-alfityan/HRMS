using System.Linq.Expressions;

using HRMS.Application.Common;
using HRMS.Application.Reporting;
using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Employees;
using HRMS.Infrastructure.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Reporting;

internal sealed class LeaveReports(HrmsDbContext db, ReportScope scope, CompanyClock clock) : ILeaveReports
{
    public async Task<PagedList<LeaveReportRow>> ListRequestsAsync(
        LeaveRequestsQuery query, CancellationToken cancellationToken = default)
    {
        var rows = await SubmittedInAsync(query.Period, query.DepartmentId, cancellationToken);

        if (query.LeaveTypeId is not null)
        {
            rows = rows.Where(row => row.Request.LeaveTypeId == query.LeaveTypeId);
        }

        rows = query.Status switch
        {
            LeaveReportStatus.Approved => rows.Where(row => row.Request.Status == LeaveRequestStatus.Approved),
            LeaveReportStatus.Rejected => rows.Where(row => row.Request.Status == LeaveRequestStatus.Rejected),
            LeaveReportStatus.Pending => rows.Where(row => LeaveRequestRules.PendingStatuses.Contains(row.Request.Status)),
            LeaveReportStatus.Cancelled => rows.Where(row => row.Request.Status == LeaveRequestStatus.Cancelled),
            _ => rows,
        };

        const int pageSize = ILeaveReports.PageSize;
        var totalCount = await rows.CountAsync(cancellationToken);
        var page = Math.Clamp(query.Page, 1, PagedList<LeaveReportRow>.PageCountFor(totalCount, pageSize));

        // Without the second key, rows with equal values could move between pages.
        var items = await Sort(rows, query.Sort, query.Descending)
            .ThenByDescending(row => row.Request.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(row => new
            {
                row.Request.EmployeeId,
                Employee = row.Employee.FirstNameEn + " " + row.Employee.LastNameEn,
                row.LeaveType,
                row.Request.StartDate,
                row.Request.EndDate,
                row.Request.WorkingDays,
                row.Request.SubmittedAtUtc,
                row.Request.Status,

                // The name stays, whatever happens to the record of the approver.
                Decision = row.Request.Approvals
                    .OrderByDescending(a => a.DecidedAtUtc).ThenByDescending(a => a.Id)
                    .Select(a => new
                    {
                        a.DecidedAtUtc,
                        Name = db.Employees.IgnoreQueryFilters()
                            .Where(e => e.Id == a.ApproverEmployeeId)
                            .Select(e => e.FirstNameEn + " " + e.LastNameEn)
                            .Single(),
                    })
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        return new PagedList<LeaveReportRow>(
            [
                .. items.Select(item => new LeaveReportRow(
                    item.EmployeeId,
                    item.Employee,
                    item.LeaveType,
                    item.StartDate,
                    item.EndDate,
                    item.WorkingDays,
                    DateOnly.FromDateTime(clock.ToCompanyTime(item.SubmittedAtUtc)),
                    item.Status,
                    item.Status is LeaveRequestStatus.Approved or LeaveRequestStatus.Rejected && item.Decision is { } decision
                        ? new LeaveReportDecision(decision.Name, DateOnly.FromDateTime(clock.ToCompanyTime(decision.DecidedAtUtc)))
                        : null)),
            ],
            totalCount,
            page,
            pageSize);
    }

    public async Task<IReadOnlyList<LeaveSummaryRow>> SummarizeAsync(
        ReportPeriod period, int? departmentId, LeaveReportGroup group, CancellationToken cancellationToken = default)
    {
        var rows = await SubmittedInAsync(period, departmentId, cancellationToken);
        var named = group == LeaveReportGroup.Department
            ? rows.Select(row => new { Id = row.Employee.DepartmentId, Name = row.Department, row.Request })
            : rows.Select(row => new { Id = row.Request.LeaveTypeId, Name = row.LeaveType, row.Request });

        return await named
            .GroupBy(row => new { row.Id, row.Name })
            .OrderBy(requests => requests.Key.Name).ThenBy(requests => requests.Key.Id)
            .Select(requests => new LeaveSummaryRow(
                requests.Key.Id,
                requests.Key.Name,
                requests.Count(row => row.Request.Status == LeaveRequestStatus.Approved),
                requests.Count(row => row.Request.Status == LeaveRequestStatus.Rejected),
                requests.Count(row => LeaveRequestRules.PendingStatuses.Contains(row.Request.Status)),
                requests.Count(row => row.Request.Status == LeaveRequestStatus.Cancelled),
                requests.Sum(row => row.Request.Status == LeaveRequestStatus.Approved ? row.Request.WorkingDays : 0)))
            .ToListAsync(cancellationToken);
    }

    private async Task<IQueryable<Row>> SubmittedInAsync(ReportPeriod period, int? departmentId, CancellationToken cancellationToken)
    {
        var employees = (await scope.EmployeesAsync(cancellationToken)).InDepartment(departmentId);
        var first = clock.StartOfDay(period.From);
        var after = period.To == DateOnly.MaxValue ? DateTime.MaxValue : clock.StartOfDay(period.To.AddDays(1));

        return
            from request in db.LeaveRequests
            where request.SubmittedAtUtc >= first && request.SubmittedAtUtc < after
            join employee in employees on request.EmployeeId equals employee.Id
            join department in db.Departments on employee.DepartmentId equals department.Id
            join type in db.LeaveTypes on request.LeaveTypeId equals type.Id
            select new Row { Request = request, Employee = employee, Department = department.NameEn, LeaveType = type.NameEn };
    }

    // Only the columns named here can be sorted; text from the address never reaches the query.
    private static IOrderedQueryable<Row> Sort(IQueryable<Row> rows, LeaveReportSort sort, bool descending)
    {
        return sort switch
        {
            LeaveReportSort.Employee => By(row => row.Employee.FirstNameEn + " " + row.Employee.LastNameEn),
            LeaveReportSort.Type => By(row => row.LeaveType),
            LeaveReportSort.StartDate => By(row => row.Request.StartDate),
            LeaveReportSort.Days => By(row => row.Request.WorkingDays),
            LeaveReportSort.Status => By(row => row.Request.Status),
            _ => By(row => row.Request.SubmittedAtUtc),
        };

        IOrderedQueryable<Row> By<TKey>(Expression<Func<Row, TKey>> column) =>
            descending ? rows.OrderByDescending(column) : rows.OrderBy(column);
    }

    private sealed class Row
    {
        public required LeaveRequest Request { get; init; }

        public required Employee Employee { get; init; }

        public required string Department { get; init; }

        public required string LeaveType { get; init; }
    }
}
