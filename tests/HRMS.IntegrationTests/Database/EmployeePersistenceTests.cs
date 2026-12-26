using HRMS.Application.Common;
using HRMS.Domain.Employees;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Database;

/// <summary>Rules that only the real database can prove: unique indexes, the soft-delete filter and RowVersion.</summary>
[Collection(DatabaseCollection.Name)]
public class EmployeePersistenceTests(TestDatabase database)
{
    [DatabaseFact]
    public async Task Migrations_MatchTheModel()
    {
        await using var db = database.CreateContext();

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.False(db.Database.HasPendingModelChanges(), "The model changed: add a new migration.");
    }

    [DatabaseFact]
    public async Task DuplicateEmployeeNumber_IsRejected()
    {
        await using var db = database.CreateContext();
        var (departmentId, positionId) = await AddDepartmentAndPositionAsync(db);
        var number = UniqueCode("E");
        db.Employees.Add(NewEmployee(number, $"{number}-a@test.local", departmentId, positionId));
        await db.SaveChangesAsync();

        db.Employees.Add(NewEmployee(number, $"{number}-b@test.local", departmentId, positionId));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        // What the user sees: a clear message, without the index name or SQL text.
        var error = new ExceptionTranslator().Translate(exception);
        Assert.Equal(new UserError(UserErrorKind.Duplicate, UserMessages.DuplicateValue), error);
    }

    [DatabaseFact]
    public async Task DeletedEmployee_IsHiddenButKept()
    {
        int employeeId;
        await using (var db = database.CreateContext())
        {
            var (departmentId, positionId) = await AddDepartmentAndPositionAsync(db);
            var number = UniqueCode("E");
            var employee = NewEmployee(number, $"{number}@test.local", departmentId, positionId);
            db.Employees.Add(employee);
            await db.SaveChangesAsync();
            employeeId = employee.Id;

            db.Employees.Remove(employee); // The interceptor turns this into a soft delete.
            await db.SaveChangesAsync();
        }

        await using (var db = database.CreateContext())
        {
            Assert.False(await db.Employees.AnyAsync(e => e.Id == employeeId));

            var row = await db.Employees.IgnoreQueryFilters().SingleAsync(e => e.Id == employeeId);
            Assert.True(row.IsDeleted);
            Assert.Equal(TestDatabase.TestUserId, row.DeletedByUserId);
            Assert.NotNull(row.DeletedAtUtc);
        }
    }

    [DatabaseFact]
    public async Task TwoUsersSavingTheSameEmployee_SecondSaveFails()
    {
        int employeeId;
        await using (var db = database.CreateContext())
        {
            var (departmentId, positionId) = await AddDepartmentAndPositionAsync(db);
            var number = UniqueCode("E");
            var employee = NewEmployee(number, $"{number}@test.local", departmentId, positionId);
            db.Employees.Add(employee);
            await db.SaveChangesAsync();
            employeeId = employee.Id;
        }

        // Two users open the same employee at the same time.
        await using var first = database.CreateContext();
        await using var second = database.CreateContext();
        var firstCopy = await first.Employees.SingleAsync(e => e.Id == employeeId);
        var secondCopy = await second.Employees.SingleAsync(e => e.Id == employeeId);

        firstCopy.Suspend("Investigation", TestData.Today);
        await first.SaveChangesAsync(); // The row's RowVersion changes here.

        secondCopy.Suspend("Another reason", TestData.Today);

        // The second user still holds the old RowVersion, so their save must not overwrite the first one.
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    private static Employee NewEmployee(string number, string email, int departmentId, int positionId) =>
        Employee.Create(number, "Test", "User", email, new DateOnly(2025, 1, 1),
            EmploymentStatus.Active, EmploymentType.FullTime, departmentId, positionId);

    private static async Task<(int DepartmentId, int PositionId)> AddDepartmentAndPositionAsync(HrmsDbContext db)
    {
        var department = Department.Create(UniqueCode("D"), "Test department");
        db.Departments.Add(department);
        await db.SaveChangesAsync();

        var position = Position.Create(UniqueCode("P"), "Test position", departmentId: department.Id);
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        return (department.Id, position.Id);
    }

    // Each test uses its own codes, so tests sharing the database never collide.
    private static string UniqueCode(string prefix) => $"{prefix}{Guid.NewGuid():N}"[..12];
}
