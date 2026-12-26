using HRMS.Application.Reporting;

namespace HRMS.Web.Models;

/// <param name="SeesEveryone">False for a department manager, whose numbers are about their team.</param>
/// <param name="RecentActivity">Null for a user who may not see the audit log.</param>
public sealed record DashboardViewModel(
    Headcount Headcount,
    PendingLeave PendingLeave,
    int NewHires,
    AttendanceTotals Attendance,
    ReportPeriod Period,
    bool SeesEveryone,
    IReadOnlyList<AuditEntry>? RecentActivity);

/// <summary>One line of a bar chart.</summary>
public sealed record Bar(string Label, int Value);
