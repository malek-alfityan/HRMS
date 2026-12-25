using HRMS.Application.Attendance;
using HRMS.Application.Identity;
using HRMS.Application.LeaveManagement;

namespace HRMS.Web.Models;

/// <param name="FirstName">Null when the account has no employee record.</param>
/// <param name="Attendance">Null for a user who does not record attendance.</param>
/// <param name="Waiting">Leave requests that wait for this user.</param>
/// <param name="Leave">Null for a user who cannot request leave.</param>
/// <param name="Accounts">Only for the Admin.</param>
public sealed record HomeViewModel(
    DateOnly Today,
    string? FirstName,
    IReadOnlyList<WaitingLeave> Waiting,
    AttendanceDay? Attendance,
    HomeLeaveViewModel? Leave,
    AccountCounts? Accounts);
