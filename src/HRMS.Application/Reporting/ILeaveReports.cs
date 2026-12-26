using HRMS.Application.Common;
using HRMS.Domain.LeaveManagement;

namespace HRMS.Application.Reporting;

/// <summary>Pending is waiting for the manager or for HR.</summary>
public enum LeaveReportStatus
{
    All,
    Approved,
    Rejected,
    Pending,
    Cancelled,
}

public enum LeaveReportSort
{
    Employee,
    Type,
    StartDate,
    Days,
    Requested,
    Status,
}

public enum LeaveReportGroup
{
    Type,
    Department,
}

/// <summary>What the user chose above the leave requests. Newest first, unless another order is chosen.</summary>
public sealed record LeaveRequestsQuery
{
    /// <summary>The day the request was submitted, not the days of the leave.</summary>
    public required ReportPeriod Period { get; init; }

    public int? DepartmentId { get; init; }

    public int? LeaveTypeId { get; init; }

    public LeaveReportStatus Status { get; init; }

    public LeaveReportSort Sort { get; init; } = LeaveReportSort.Requested;

    public bool Descending { get; init; } = true;

    public int Page { get; init; } = 1;
}

/// <summary>Who gave the final answer.</summary>
public sealed record LeaveReportDecision(string Name, DateOnly Date);

/// <param name="Decision">Only for approved and rejected requests.</param>
public sealed record LeaveReportRow(
    int EmployeeId,
    string Employee,
    string LeaveType,
    DateOnly StartDate,
    DateOnly EndDate,
    int WorkingDays,
    DateOnly RequestedOn,
    LeaveRequestStatus Status,
    LeaveReportDecision? Decision);

/// <param name="Id">Of the leave type or the department.</param>
/// <param name="DaysApproved">Working days of the approved requests.</param>
public sealed record LeaveSummaryRow(int Id, string Name, int Approved, int Rejected, int Pending, int Cancelled, int DaysApproved)
{
    public int Requests => Approved + Rejected + Pending + Cancelled;

    /// <summary>From 0 to 1, of the requests with a final answer. Null when there are none.</summary>
    public double? ApprovalRate => Approved + Rejected == 0 ? null : (double)Approved / (Approved + Rejected);
}

/// <summary>
/// The reports about leave (FR-07). Both count the requests submitted in the period, so their numbers agree.
/// They do not show the reason of a request or of a rejection, because it can be personal.
/// </summary>
public interface ILeaveReports
{
    const int PageSize = 20;

    /// <summary>A page number past the end gives the last page.</summary>
    Task<PagedList<LeaveReportRow>> ListRequestsAsync(
        LeaveRequestsQuery query, int pageSize = PageSize, CancellationToken cancellationToken = default);

    /// <summary>In alphabetical order, only leave types or departments with requests.</summary>
    Task<IReadOnlyList<LeaveSummaryRow>> SummarizeAsync(
        ReportPeriod period, int? departmentId, LeaveReportGroup group, CancellationToken cancellationToken = default);
}
