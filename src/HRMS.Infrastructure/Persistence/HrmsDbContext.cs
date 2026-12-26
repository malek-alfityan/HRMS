using HRMS.Domain.Attendance;
using HRMS.Domain.Audit;
using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;
using HRMS.Domain.Notifications;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Identity;

using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace HRMS.Infrastructure.Persistence;

/// <summary>
/// The single EF Core context for the whole modular monolith: one database, one transaction per save.
/// Table rules (keys, indexes, lengths) live in one configuration class per entity, inside each
/// module's folder, and are picked up by ApplyConfigurationsFromAssembly.
/// IdentityDbContext adds the ASP.NET Core Identity tables (AspNetUsers, AspNetRoles, ...) to the same database.
/// </summary>
public sealed class HrmsDbContext : IdentityDbContext<ApplicationUser>
{
    public HrmsDbContext(DbContextOptions<HrmsDbContext> options)
        : base(options)
    {
        // Nothing is ever cascade-deleted here: every foreign key is Restrict and deletes are soft.
        // Without this, Remove() on an employee with loaded history fails before the auditing
        // interceptor can turn the delete into a soft delete.
        ChangeTracker.CascadeDeleteTiming = CascadeTiming.Never;
        ChangeTracker.DeleteOrphansTiming = CascadeTiming.Never;
    }

    // Organization
    public DbSet<Department> Departments => Set<Department>();

    public DbSet<Position> Positions => Set<Position>();

    // Employees
    public DbSet<Employee> Employees => Set<Employee>();

    public DbSet<EmploymentHistory> EmploymentHistory => Set<EmploymentHistory>();

    public DbSet<Suspension> Suspensions => Set<Suspension>();

    // Attendance
    public DbSet<AttendanceSession> AttendanceSessions => Set<AttendanceSession>();

    public DbSet<WorkSettings> WorkSettings => Set<WorkSettings>();

    public DbSet<PublicHoliday> PublicHolidays => Set<PublicHoliday>();

    // Leave management
    public DbSet<LeaveType> LeaveTypes => Set<LeaveType>();

    public DbSet<LeaveBalance> LeaveBalances => Set<LeaveBalance>();

    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();

    public DbSet<LeaveApproval> LeaveApprovals => Set<LeaveApproval>();

    // Shared
    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    /// <summary>The database counter behind employee numbers. Two people adding employees at once never get the same number.</summary>
    public const string EmployeeNumberSequence = "EmployeeNumbers";

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // All DateTime values are UTC (see UtcDateTimeConverter).
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasSequence<int>(EmployeeNumberSequence);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(HrmsDbContext).Assembly);
    }
}
