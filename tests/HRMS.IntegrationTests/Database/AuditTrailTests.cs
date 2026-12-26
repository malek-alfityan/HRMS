using System.Text.Json;

using HRMS.Domain.Attendance;
using HRMS.Domain.Audit;
using HRMS.Domain.Employees;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Database;

/// <summary>Every change to a business record writes one audit entry, saved together with the change.</summary>
[Collection(DatabaseCollection.Name)]
public class AuditTrailTests(TestDatabase database)
{
    [DatabaseFact]
    public async Task Create_WritesWhoWhatAndNewValues()
    {
        await using var db = database.CreateContext();
        var department = Department.Create(UniqueCode("D"), "Finance", "المالية");
        db.Departments.Add(department);
        await db.SaveChangesAsync();

        var log = Assert.Single(await LogsOfAsync("Department", department.Id));
        Assert.Equal("Department.Created", log.Action);
        Assert.Equal(TestDatabase.TestUserId, log.ActorUserId);
        Assert.Equal(TestDatabase.TestCorrelationId, log.CorrelationId);
        Assert.Equal(AuditSource.Web, log.Source);
        Assert.Equal(AuditOutcome.Success, log.Outcome);
        Assert.Equal((null, "Finance"), Change(log, "NameEn"));
        Assert.Contains("المالية", log.ChangesJson); // Readable, not \u codes.
        Assert.DoesNotContain("CreatedAtUtc", log.ChangesJson);
    }

    [DatabaseFact]
    public async Task Update_WritesOnlyTheChangedFields()
    {
        await using var db = database.CreateContext();
        var department = await AddDepartmentAsync(db);

        department.UpdateDetails(department.Code, "New name", null, null, department.MaxLeavePercent);
        await db.SaveChangesAsync();

        var log = (await LogsOfAsync("Department", department.Id))[^1];
        Assert.Equal("Department.Updated", log.Action);
        Assert.Equal(("Test department", "New name"), Change(log, "NameEn"));
        Assert.Single(Fields(log));
    }

    [DatabaseFact]
    public async Task SaveWithoutRealChange_WritesNothing()
    {
        await using var db = database.CreateContext();
        var department = await AddDepartmentAsync(db);

        db.Entry(department).State = EntityState.Modified; // Marked as changed, but every value is the same.
        await db.SaveChangesAsync();

        Assert.Single(await LogsOfAsync("Department", department.Id)); // Only "Created".
    }

    [DatabaseFact]
    public async Task DeleteAndRestore_AreNamedAsSuch()
    {
        await using var db = database.CreateContext();
        var department = await AddDepartmentAsync(db);

        db.Departments.Remove(department);
        await db.SaveChangesAsync();
        db.Entry(department).Property(d => d.IsDeleted).CurrentValue = false;
        await db.SaveChangesAsync();

        Assert.Equal(
            ["Department.Created", "Department.Deleted", "Department.Restored"],
            (await LogsOfAsync("Department", department.Id)).Select(l => l.Action));
    }

    [DatabaseFact]
    public async Task HardDelete_KeepsTheOldValues()
    {
        await using var db = database.CreateContext();
        var holiday = PublicHoliday.Create(new DateOnly(2031, 5, 25), "Independence Day", null, HolidaySource.Manual);
        db.PublicHolidays.Add(holiday);
        await db.SaveChangesAsync();
        var id = holiday.Id;

        db.PublicHolidays.Remove(holiday);
        await db.SaveChangesAsync();

        var log = (await LogsOfAsync("PublicHoliday", id))[^1];
        Assert.Equal("PublicHoliday.Deleted", log.Action);
        Assert.Equal(("Independence Day", null), Change(log, "NameEn"));
    }

    [DatabaseFact]
    public async Task PrivateFields_AreHiddenButEnumsAreReadable()
    {
        await using var db = database.CreateContext();
        var employee = await AddEmployeeAsync(db);

        employee.Suspend("Confidential reason", TestData.Today);
        await db.SaveChangesAsync();

        var log = (await LogsOfAsync("Employee", employee.Id))[^1];
        Assert.Equal((null, "[hidden]"), Change(log, "SuspensionReason"));
        Assert.Equal(("Active", "Suspended"), Change(log, "EmploymentStatus"));
        Assert.DoesNotContain("Confidential", log.ChangesJson);
    }

    [DatabaseFact]
    public async Task FailedSave_WritesNoEntry_AndRetryWritesOne()
    {
        await using var db = database.CreateContext();
        var first = await AddDepartmentAsync(db);
        var second = await AddDepartmentAsync(db);
        var third = Department.Create(first.Code, "Duplicate code");

        // One changed record and one new record that breaks the unique code: nothing may be saved.
        second.Deactivate();
        db.Departments.Add(third);
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Single(await LogsOfAsync("Department", second.Id));

        third.UpdateDetails(UniqueCode("D"), "Fixed code", null, null, 20);
        await db.SaveChangesAsync();

        Assert.Equal(2, (await LogsOfAsync("Department", second.Id)).Count);
        Assert.Single(await LogsOfAsync("Department", third.Id));
    }

    [DatabaseFact]
    public async Task CallersTransaction_IsRespected()
    {
        int id;
        await using (var db = database.CreateContext())
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            id = (await AddDepartmentAsync(db)).Id;
            await transaction.RollbackAsync(); // The use case changed its mind: record and entry both go.
        }

        Assert.Empty(await LogsOfAsync("Department", id));
    }

    [DatabaseFact]
    public void SynchronousSave_IsAuditedToo()
    {
        using var db = database.CreateContext();
        var department = Department.Create(UniqueCode("D"), "Test department");
        db.Departments.Add(department);
        db.SaveChanges();

        var id = department.Id.ToString();
        Assert.Equal(1, db.AuditLogs.Count(l => l.EntityName == "Department" && l.EntityId == id));
    }

    // A separate context, so the test sees only what was really committed.
    private async Task<List<AuditLog>> LogsOfAsync(string entityName, int id)
    {
        await using var db = database.CreateContext();
        var entityId = id.ToString();
        return await db.AuditLogs.AsNoTracking()
            .Where(l => l.EntityName == entityName && l.EntityId == entityId)
            .OrderBy(l => l.Id)
            .ToListAsync();
    }

    private static Dictionary<string, JsonElement> Fields(AuditLog log) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(log.ChangesJson!)!;

    private static (string? Old, string? New) Change(AuditLog log, string field)
    {
        var change = Fields(log)[field];
        return (change.GetProperty("old").GetString(), change.GetProperty("new").GetString());
    }

    private static async Task<Department> AddDepartmentAsync(HrmsDbContext db)
    {
        var department = Department.Create(UniqueCode("D"), "Test department");
        db.Departments.Add(department);
        await db.SaveChangesAsync();
        return department;
    }

    private static async Task<Employee> AddEmployeeAsync(HrmsDbContext db)
    {
        var department = await AddDepartmentAsync(db);
        var position = Position.Create(UniqueCode("P"), "Test position");
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var number = UniqueCode("E");
        var employee = Employee.Create(number, "Test", "User", $"{number}@test.local", new DateOnly(2025, 1, 1),
            EmploymentStatus.Active, EmploymentType.FullTime, department.Id, position.Id);
        db.Employees.Add(employee);
        await db.SaveChangesAsync();
        return employee;
    }

    private static string UniqueCode(string prefix) => $"{prefix}{Guid.NewGuid():N}"[..12];
}
