using HRMS.Domain.Common;

namespace HRMS.Domain.Notifications;

/// <summary>
/// An in-app notification (used instead of email). Shared by the modules through INotificationSender.
/// The text is not stored: MessageKey is translated when shown, so it appears in the reader's language,
/// with the name and dates kept next to it.
/// Old notifications may be deleted for real; see docs/decisions/0001-deletion-policy.md.
/// </summary>
public sealed class Notification : Entity
{
    public const int UserIdMaxLength = 450;
    public const int MessageKeyMaxLength = 100;
    public const int RelatedEntityMaxLength = 100;
    public const int EmployeeNameMaxLength = 200;

    // Used by EF Core when it loads a row; the parameter names match the properties.
    private Notification(
        string recipientUserId,
        NotificationType type,
        string messageKey,
        string? employeeName,
        DateOnly? firstDay,
        DateOnly? lastDay,
        string? relatedEntity,
        int? relatedId,
        DateTime createdAtUtc)
    {
        RecipientUserId = recipientUserId;
        Type = type;
        MessageKey = messageKey;
        EmployeeName = employeeName;
        FirstDay = firstDay;
        LastDay = lastDay;
        RelatedEntity = relatedEntity;
        RelatedId = relatedId;
        CreatedAtUtc = createdAtUtc;
    }

    public string RecipientUserId { get; private set; }

    public NotificationType Type { get; private set; }

    /// <summary>Key of the text in the resource files, for example "Leave.Submitted".</summary>
    public string MessageKey { get; private set; }

    /// <summary>The employee the text mentions; null when it speaks to the reader about themselves.</summary>
    public string? EmployeeName { get; private set; }

    /// <summary>The day the text mentions, or the first day of a period.</summary>
    public DateOnly? FirstDay { get; private set; }

    /// <summary>The last day of a period; null when the text mentions one day.</summary>
    public DateOnly? LastDay { get; private set; }

    /// <summary>What the notification is about, for example "LeaveRequest", so the page can link to it.</summary>
    public string? RelatedEntity { get; private set; }

    public int? RelatedId { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public bool IsRead { get; private set; }

    public DateTime? ReadAtUtc { get; private set; }

    public static Notification Create(
        string recipientUserId,
        NotificationType type,
        string messageKey,
        DateTime createdAtUtc,
        string? employeeName = null,
        DateOnly? firstDay = null,
        DateOnly? lastDay = null,
        string? relatedEntity = null,
        int? relatedId = null) =>
        new(
            Guard.Required(recipientUserId, UserIdMaxLength, "Recipient"),
            Enum.IsDefined(type) ? type : throw new DomainException("Notification type is not valid."),
            Guard.Required(messageKey, MessageKeyMaxLength, "Message key"),
            Guard.Optional(employeeName, EmployeeNameMaxLength, "Employee name"),
            firstDay,
            lastDay,
            Guard.Optional(relatedEntity, RelatedEntityMaxLength, "Related entity"),
            relatedId is null ? null : Guard.ValidId(relatedId.Value, "Related record"),
            Guard.Utc(createdAtUtc, "Created time"));

    /// <summary>Marks the notification as read. Reading it again keeps the first read time.</summary>
    public void MarkAsRead(DateTime readAtUtc)
    {
        if (IsRead)
        {
            return;
        }

        ReadAtUtc = Guard.Utc(readAtUtc, "Read time");
        IsRead = true;
    }
}
