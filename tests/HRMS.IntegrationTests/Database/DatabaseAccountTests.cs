using HRMS.Domain.Audit;
using HRMS.Infrastructure.Persistence;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Database;

/// <summary>The script that limits the database account of the site on a server (docs/deployment/database-account.sql).</summary>
[Collection(DatabaseCollection.Name)]
public sealed class DatabaseAccountTests(TestDatabase database)
{
    private const int PermissionDenied = 229;
    private const string Account = "SiteAccountTest";

    [DatabaseFact]
    public async Task SiteAccount_CanWork_ButCannotChangeTheAuditLog()
    {
        await using var db = database.CreateContext();
        await db.Database.OpenConnectionAsync(); // One connection, so that the next lines run as the account.
        await ExecuteAsync(db, $"CREATE USER [{Account}] WITHOUT LOGIN");
        await ExecuteAsync(db, (await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "database-account.sql")))
            .Replace("$(SiteAccount)", Account, StringComparison.Ordinal));
        await ExecuteAsync(db, $"EXECUTE AS USER = '{Account}'");

        try
        {
            db.AuditLogs.Add(AuditLog.Record(
                null, "Test.Account", "Test", "1", DateTime.UtcNow, AuditOutcome.Success, AuditSource.System, null, null));
            await db.SaveChangesAsync();
            Assert.True(await db.AuditLogs.AnyAsync(log => log.Action == "Test.Account"));

            await AssertDeniedAsync(db, "UPDATE AuditLogs SET Action = 'Changed'");
            await AssertDeniedAsync(db, "DELETE FROM AuditLogs");
            await Assert.ThrowsAsync<SqlException>(() => ExecuteAsync(db, "TRUNCATE TABLE AuditLogs"));
            await Assert.ThrowsAsync<SqlException>(() => ExecuteAsync(db, "ALTER TABLE AuditLogs ADD Extra int"));

            // The rest of the system still works: changing a record, and the counter of the employee numbers.
            await ExecuteAsync(db, "UPDATE WorkSettings SET LateGraceMinutes = LateGraceMinutes");
            await ExecuteAsync(db, $"DECLARE @next int = NEXT VALUE FOR [{HrmsDbContext.EmployeeNumberSequence}]");
        }
        finally
        {
            await ExecuteAsync(db, "REVERT");
            await ExecuteAsync(db, $"DROP USER [{Account}]");
        }
    }

    private static async Task AssertDeniedAsync(HrmsDbContext db, string sql) =>
        Assert.Equal(PermissionDenied, (await Assert.ThrowsAsync<SqlException>(() => ExecuteAsync(db, sql))).Number);

    private static async Task ExecuteAsync(HrmsDbContext db, string sql)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }
}
