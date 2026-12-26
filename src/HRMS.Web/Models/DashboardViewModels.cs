using HRMS.Application.Reporting;

namespace HRMS.Web.Models;

/// <param name="SeesEveryone">False for a department manager, whose numbers are about their team.</param>
/// <param name="From">The chosen period, both days included.</param>
public sealed record DashboardViewModel(
    Headcount Headcount,
    PendingLeave PendingLeave,
    int NewHires,
    AttendanceTotals Attendance,
    DateOnly From,
    DateOnly To,
    bool SeesEveryone);

/// <summary>One line of a bar chart.</summary>
public sealed record Bar(string Label, int Value);
