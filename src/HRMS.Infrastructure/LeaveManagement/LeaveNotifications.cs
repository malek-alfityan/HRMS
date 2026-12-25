using HRMS.Application.Employees.Contracts;
using HRMS.Application.Notifications.Contracts;
using HRMS.Domain.LeaveManagement;
using HRMS.Domain.Notifications;

namespace HRMS.Infrastructure.LeaveManagement;

/// <summary>Tells the next person that a request waits for them, and the employee what was decided. The caller saves.</summary>
internal sealed class LeaveNotifications(LeaveApprovers approvers, IEmployeeSummaries employees, INotificationSender sender)
{
    /// <param name="request">Already saved, because the notification links to its id.</param>
    public async Task AddAsync(LeaveRequest request, CancellationToken cancellationToken)
    {
        var employee = await employees.GetContactsAsync(request.EmployeeId, cancellationToken);

        if (request.Status is LeaveRequestStatus.Approved or LeaveRequestStatus.Rejected)
        {
            if (employee.UserId is not null)
            {
                Add(employee.UserId, NotificationType.LeaveRequestDecided, employeeName: null,
                    request.Status == LeaveRequestStatus.Approved ? NotificationKeys.OwnLeaveApproved : NotificationKeys.OwnLeaveRejected);
            }

            return;
        }

        foreach (var userId in await approvers.ListDecidersAsync(request, cancellationToken))
        {
            Add(userId, NotificationType.LeaveRequestSubmitted, employee.Name, NotificationKeys.LeaveWaiting);
        }

        void Add(string userId, NotificationType type, string? employeeName, string messageKey) =>
            sender.Add(new NewNotification(
                userId, type, messageKey, employeeName, request.StartDate, request.EndDate, nameof(LeaveRequest), request.Id));
    }
}
