using HRMS.Application.Audit.Contracts;
using HRMS.Application.Common;
using HRMS.Domain.Audit;
using HRMS.Infrastructure.Persistence;
using HRMS.Infrastructure.Persistence.Interceptors;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Database;

/// <summary>
/// A real SQL Server database just for tests ("HrmsTests" on LocalDB, separate from HrmsDev).
/// It is dropped and rebuilt from the migrations once per test run, then dropped at the end.
/// On a machine without LocalDB, set the HRMS_TEST_DB environment variable to another SQL Server.
/// </summary>
public sealed class TestDatabase : IAsyncLifetime
{
    public const string ConnectionStringVariable = "HRMS_TEST_DB";
    public const string TestUserId = "test-user";
    public const string TestCorrelationId = "test-request";

    private const string LocalDbConnectionString =
        "Server=(localdb)\\MSSQLLocalDB;Database=HrmsTests;Trusted_Connection=True";

    private static readonly string? CustomConnectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable);

    /// <summary>LocalDB exists only on Windows; elsewhere the tests need HRMS_TEST_DB.</summary>
    public static bool IsAvailable => OperatingSystem.IsWindows() || CustomConnectionString is not null;

    public static string ConnectionString => CustomConnectionString ?? LocalDbConnectionString;

    public HrmsDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<HrmsDbContext>()
            .UseSqlServer(ConnectionString)
            .AddInterceptors(new AuditingSaveChangesInterceptor(new TestCurrentUser(), new TestAuditContext(), TimeProvider.System))
            .Options);

    public async Task InitializeAsync()
    {
        if (!IsAvailable)
        {
            return;
        }

        await using var db = CreateContext();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync(); // Builds the tables from the real migrations, so they are tested too.
    }

    public async Task DisposeAsync()
    {
        if (!IsAvailable)
        {
            return;
        }

        await using var db = CreateContext();
        await db.Database.EnsureDeletedAsync();
    }

    private sealed class TestCurrentUser : ICurrentUser
    {
        public string? UserId => TestUserId;

        public bool HasPermission(string permission) => false;
    }

    private sealed class TestAuditContext : IAuditContext
    {
        public AuditSource Source => AuditSource.Web;

        public string? CorrelationId => TestCorrelationId;
    }
}

/// <summary>Every test class in this collection shares one TestDatabase.</summary>
[CollectionDefinition(Name)]
public sealed class DatabaseCollection : ICollectionFixture<TestDatabase>
{
    public const string Name = "Database";
}

/// <summary>A test that needs the real database; skipped when none is available.</summary>
public sealed class DatabaseFactAttribute : FactAttribute
{
    public DatabaseFactAttribute()
    {
        if (!TestDatabase.IsAvailable)
        {
            Skip = $"Needs SQL Server LocalDB (Windows) or the {TestDatabase.ConnectionStringVariable} environment variable.";
        }
    }
}

/// <summary>Same as DatabaseFact, for a test with several inputs.</summary>
public sealed class DatabaseTheoryAttribute : TheoryAttribute
{
    public DatabaseTheoryAttribute() => Skip = new DatabaseFactAttribute().Skip;
}
