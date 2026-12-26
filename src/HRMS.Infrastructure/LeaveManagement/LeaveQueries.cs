using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Persistence;

namespace HRMS.Infrastructure.LeaveManagement;

/// <summary>Conditions on leave that several modules need, each written once.</summary>
internal static class LeaveQueries
{
    /// <summary>The ids of the employees with approved leave on this day, also when it is a weekend inside the leave.</summary>
    public static IQueryable<int> EmployeesOnLeave(this HrmsDbContext db, DateOnly day) =>
        db.LeaveRequests
            .Where(r => r.Status == LeaveRequestStatus.Approved && r.StartDate <= day && r.EndDate >= day)
            .Select(r => r.EmployeeId);
}
