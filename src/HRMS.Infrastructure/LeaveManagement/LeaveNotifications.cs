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
        if (request.Status is LeaveRequestStatus.Approved or LeaveRequestStatus.Rejected)
        {
            var employee = await employees.GetContactsAsync(request.EmployeeId, cancellationToken);
            if (employee.UserId is not null)
            {
                Add(request, employee.UserId, NotificationType.LeaveRequestDecided, employeeName: null,
                    request.Status == LeaveRequestStatus.Approved ? NotificationKeys.OwnLeaveApproved : NotificationKeys.OwnLeaveRejected);
            }

            return;
        }

        await AddWaitingAsync(request, alreadyTold: [], cancellationToken);
    }

    /// <summary>Tells the employee that approved leave now counts more or fewer days.</summary>
    public async Task AddDaysChangedAsync(LeaveRequest request, string messageKey, CancellationToken cancellationToken)
    {
        if ((await employees.GetContactsAsync(request.EmployeeId, cancellationToken)).UserId is { } userId)
        {
            Add(request, userId, NotificationType.LeaveDaysChanged, employeeName: null, messageKey);
        }
    }

    /// <summary>Tells the people who can decide now, except those who knew about the request before.</summary>
    public async Task AddWaitingAsync(
        LeaveRequest request, IReadOnlyCollection<string> alreadyTold, CancellationToken cancellationToken)
    {
        var deciders = (await approvers.ListDecidersAsync(request, cancellationToken)).Except(alreadyTold).ToList();
        if (deciders.Count == 0)
        {
            return;
        }

        var employee = await employees.GetContactsAsync(request.EmployeeId, cancellationToken);
        foreach (var userId in deciders)
        {
            Add(request, userId, NotificationType.LeaveRequestSubmitted, employee.Name, NotificationKeys.LeaveWaiting);
        }
    }

    private void Add(LeaveRequest request, string userId, NotificationType type, string? employeeName, string messageKey) =>
        sender.Add(new NewNotification(
            userId, type, messageKey, employeeName, request.StartDate, request.EndDate, nameof(LeaveRequest), request.Id));
}
