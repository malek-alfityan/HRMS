using HRMS.Domain.Audit;
using HRMS.Domain.Employees;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Persistence;
using HRMS.Infrastructure.Persistence.Interceptors;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Persistence;

/// <summary>
/// Checks the save rules on EF's change tracker. No database is opened: the rules run before
/// anything is sent to SQL Server. Real database tests come later.
/// </summary>
public class AuditingRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc);

    private static HrmsDbContext NewContext() =>
        new(new DbContextOptionsBuilder<HrmsDbContext>()
            .UseSqlServer("Server=unused;Database=unused")
            .Options);

    // Tracks an entity as if it had been loaded from the database (with an id, unchanged).
    private static void AttachAsSaved<T>(HrmsDbContext db, T entity)
        where T : class
    {
        var entry = db.Entry(entity);
        entry.Property("Id").CurrentValue = 1;
        entry.State = EntityState.Unchanged;
    }

    [Fact]
    public void Added_FillsCreatedColumns()
    {
        using var db = NewContext();
        var department = Department.Create("FIN", "Finance");
        db.Departments.Add(department);

        AuditingSaveChangesInterceptor.ApplyRules(db.ChangeTracker, "user-1", Now);

        Assert.Equal(Now, department.CreatedAtUtc);
        Assert.Equal("user-1", department.CreatedByUserId);
        Assert.Null(department.UpdatedAtUtc);
    }

    [Fact]
    public void Modified_FillsUpdatedColumns()
    {
        using var db = NewContext();
        var department = Department.Create("FIN", "Finance");
        AttachAsSaved(db, department);

        department.Deactivate();
        db.ChangeTracker.DetectChanges();
        AuditingSaveChangesInterceptor.ApplyRules(db.ChangeTracker, "user-2", Now);

        Assert.Equal(Now, department.UpdatedAtUtc);
        Assert.Equal("user-2", department.UpdatedByUserId);
    }

    [Fact]
    public void Deleted_SoftDeletable_BecomesSoftDelete()
    {
        using var db = NewContext();
        var department = Department.Create("FIN", "Finance");
        AttachAsSaved(db, department);

        db.Departments.Remove(department);
        AuditingSaveChangesInterceptor.ApplyRules(db.ChangeTracker, "user-3", Now);

        Assert.Equal(EntityState.Modified, db.Entry(department).State);
        Assert.True(department.IsDeleted);
        Assert.Equal(Now, department.DeletedAtUtc);
        Assert.Equal("user-3", department.DeletedByUserId);
    }

    [Fact]
    public void Deleted_EmployeeWithLoadedHistory_BecomesSoftDeleteAndKeepsHistory()
    {
        using var db = NewContext();
        var employee = Employee.Create("EMP-1", "Test", "User", "test@test.local", new DateOnly(2025, 1, 1),
            EmploymentStatus.Active, EmploymentType.FullTime, departmentId: 1, positionId: 1);
        AttachAsSaved(db, employee);
        var hireRow = employee.History.Single();
        AttachAsSaved(db, hireRow); // Every employee has at least the hire row loaded.

        // Must not throw: EF would otherwise try to cascade the delete to the history row.
        db.Employees.Remove(employee);
        AuditingSaveChangesInterceptor.ApplyRules(db.ChangeTracker, "user-4", Now);

        Assert.Equal(EntityState.Modified, db.Entry(employee).State);
        Assert.True(employee.IsDeleted);
        Assert.Equal(EntityState.Unchanged, db.Entry(hireRow).State);
    }

    [Fact]
    public void AuditLog_CannotBeDeleted()
    {
        using var db = NewContext();
        var entry = AuditLog.Record("user-1", "Employee.Created", "Employee", "1", Now, AuditOutcome.Success, AuditSource.Web);
        AttachAsSaved(db, entry);

        db.AuditLogs.Remove(entry);

        Assert.Throws<InvalidOperationException>(() =>
            AuditingSaveChangesInterceptor.ApplyRules(db.ChangeTracker, "user-1", Now));
    }

    [Fact]
    public void SoftDeletableEntities_HaveQueryFilter()
    {
        using var db = NewContext();

        var filtered = db.Model.GetEntityTypes()
            .Where(t => t.GetDeclaredQueryFilters().Count > 0)
            .Select(t => t.ClrType.Name)
            .Order();

        Assert.Equal(["Department", "Employee", "LeaveType", "Position"], filtered);
    }
}
