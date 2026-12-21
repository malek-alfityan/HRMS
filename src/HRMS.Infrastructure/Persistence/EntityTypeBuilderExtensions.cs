using HRMS.Domain.Common;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HRMS.Infrastructure.Persistence;

/// <summary>Column rules shared by many tables, so each configuration stays short.</summary>
internal static class EntityTypeBuilderExtensions
{
    public const int UserIdMaxLength = 450;
    public const int EnumMaxLength = 30;
    public const string RowVersion = "RowVersion";
    public const string NotDeletedFilter = "[IsDeleted] = 0";

    /// <summary>CreatedAtUtc, CreatedByUserId, UpdatedAtUtc, UpdatedByUserId.</summary>
    public static EntityTypeBuilder<T> HasAuditColumns<T>(this EntityTypeBuilder<T> builder)
        where T : AuditableEntity
    {
        builder.Property(e => e.CreatedByUserId).HasMaxLength(UserIdMaxLength);
        builder.Property(e => e.UpdatedByUserId).HasMaxLength(UserIdMaxLength);
        return builder;
    }

    /// <summary>
    /// IsDeleted, DeletedAtUtc, DeletedByUserId, and a global query filter that hides deleted rows
    /// from every normal query. Use IgnoreQueryFilters() where deleted rows must be seen (restore, audit).
    /// </summary>
    public static EntityTypeBuilder<T> HasSoftDeleteColumns<T>(this EntityTypeBuilder<T> builder)
        where T : class, ISoftDeletable
    {
        builder.Property(e => e.DeletedByUserId).HasMaxLength(UserIdMaxLength);
        builder.HasQueryFilter(e => !e.IsDeleted);
        return builder;
    }

    /// <summary>
    /// A SQL Server rowversion column, kept out of the Domain as a shadow property. Saving a row that
    /// someone else changed in the meantime fails with a concurrency error instead of overwriting.
    /// </summary>
    public static EntityTypeBuilder<T> HasRowVersion<T>(this EntityTypeBuilder<T> builder)
        where T : class
    {
        builder.Property<byte[]>(RowVersion).IsRowVersion();
        return builder;
    }

    /// <summary>Stores an enum as readable text, for example "Active" instead of 1.</summary>
    public static PropertyBuilder<TEnum> AsText<TEnum>(this PropertyBuilder<TEnum> property) =>
        property.HasConversion<string>().HasMaxLength(EnumMaxLength);
}
