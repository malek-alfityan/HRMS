using HRMS.Application.Attendance;
using HRMS.Application.Identity;

namespace HRMS.Web.Models;

/// <param name="FirstName">Null when the account has no employee record.</param>
/// <param name="Attendance">Null for a user who does not record attendance.</param>
/// <param name="Leave">Null for a user who cannot request leave.</param>
/// <param name="Accounts">Only for the Admin.</param>
public sealed record HomeViewModel(
    DateOnly Today, string? FirstName, AttendanceDay? Attendance, HomeLeaveViewModel? Leave, AccountCounts? Accounts);
