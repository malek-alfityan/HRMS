using HRMS.Domain.Common;
using HRMS.Domain.Notifications;

namespace HRMS.UnitTests.Notifications;

public class NotificationTests
{
    private static readonly DateTime Now = new(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Create_StartsUnread()
    {
        var notification = Notification.Create("user-1", NotificationType.LeaveRequestSubmitted, "Leave.Submitted", Now,
            relatedEntity: "LeaveRequest", relatedId: 42);

        Assert.False(notification.IsRead);
        Assert.Equal(42, notification.RelatedId);
    }

    [Fact]
    public void MarkAsRead_KeepsFirstReadTime()
    {
        var notification = Notification.Create("user-1", NotificationType.MissingCheckOut, "Attendance.Missing", Now);

        notification.MarkAsRead(Now.AddMinutes(5));
        notification.MarkAsRead(Now.AddMinutes(9));

        Assert.True(notification.IsRead);
        Assert.Equal(Now.AddMinutes(5), notification.ReadAtUtc);
    }

    [Fact]
    public void Create_RejectsMissingRecipient()
    {
        Assert.Throws<DomainException>(() =>
            Notification.Create(" ", NotificationType.MissingCheckOut, "Attendance.Missing", Now));
    }
}
