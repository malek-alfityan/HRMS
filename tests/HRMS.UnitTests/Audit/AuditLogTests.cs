using HRMS.Domain.Audit;
using HRMS.Domain.Common;

namespace HRMS.UnitTests.Audit;

public class AuditLogTests
{
    private static readonly DateTime Now = new(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Record_KeepsAllValues()
    {
        var entry = AuditLog.Record("user-1", "Employee.Transferred", "Employee", "100", Now,
            AuditOutcome.Success, AuditSource.Web, "req-1", """{"DepartmentId":{"old":1,"new":3}}""");

        Assert.Equal("Employee.Transferred", entry.Action);
        Assert.Equal("100", entry.EntityId);
        Assert.Equal(AuditSource.Web, entry.Source);
        Assert.NotNull(entry.ChangesJson);
    }

    [Fact]
    public void Record_AllowsUnknownActorForFailedLogin()
    {
        var entry = AuditLog.Record(null, "Auth.LoginFailed", "User", null, Now, AuditOutcome.Failure, AuditSource.Web);

        Assert.Null(entry.ActorUserId);
        Assert.Equal(AuditOutcome.Failure, entry.Outcome);
    }

    [Fact]
    public void Record_RejectsNonUtcTime()
    {
        var local = new DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Local);

        Assert.Throws<DomainException>(() =>
            AuditLog.Record("user-1", "Employee.Created", "Employee", "1", local, AuditOutcome.Success, AuditSource.Web));
    }
}
