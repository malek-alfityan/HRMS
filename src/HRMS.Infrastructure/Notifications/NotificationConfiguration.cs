using HRMS.Domain.Notifications;
using HRMS.Infrastructure.Identity;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HRMS.Infrastructure.Notifications;

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.Property(n => n.RecipientUserId).HasMaxLength(Notification.UserIdMaxLength);
        builder.Property(n => n.MessageKey).HasMaxLength(Notification.MessageKeyMaxLength);
        builder.Property(n => n.EmployeeName).HasMaxLength(Notification.EmployeeNameMaxLength);
        builder.Property(n => n.RelatedEntity).HasMaxLength(Notification.RelatedEntityMaxLength);
        builder.Property(n => n.Type).AsText();

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(n => n.RecipientUserId)
            .OnDelete(DeleteBehavior.Restrict);

        // The bell icon asks "unread notifications of this user" all the time.
        builder.HasIndex(n => new { n.RecipientUserId, n.IsRead });
    }
}
