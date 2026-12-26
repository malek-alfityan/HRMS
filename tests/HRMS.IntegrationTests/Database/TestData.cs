using HRMS.Domain.Employees;
using HRMS.Domain.Organization;

namespace HRMS.IntegrationTests.Database;

/// <summary>A department and a position in it.</summary>
public sealed record TestHome(int DepartmentId, int PositionId);

/// <summary>Records that most tests need before they can start. Every call adds new ones, so tests never share data.</summary>
public static class TestData
{
    public static readonly DateOnly HireDate = new(2025, 1, 1);

    public static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    public static async Task<TestHome> AddHomeAsync(this TestDatabase database, string departmentName = "Test department")
    {
        await using var db = database.CreateContext();
        var department = Department.Create(UniqueCode(), departmentName);
        db.Departments.Add(department);
        await db.SaveChangesAsync();
        var position = Position.Create(UniqueCode(), "Test position", departmentId: department.Id);
        db.Positions.Add(position);
        await db.SaveChangesAsync();
        return new TestHome(department.Id, position.Id);
    }

    public static async Task<int> AddEmployeeAsync(
        this TestDatabase database,
        TestHome home,
        int? managerId = null,
        string? userId = null,
        string firstName = "Sami",
        string? email = null,
        EmploymentStatus status = EmploymentStatus.Active,
        DateOnly? contractEndDate = null,
        DateOnly? hireDate = null)
    {
        await using var db = database.CreateContext();
        var number = UniqueCode();
        var employee = Employee.Create(
            number, firstName, "User", email ?? $"{number}@test.local", hireDate ?? HireDate,
            status == EmploymentStatus.Suspended ? EmploymentStatus.Active : status,
            contractEndDate is null ? EmploymentType.FullTime : EmploymentType.Contract,
            home.DepartmentId, home.PositionId, managerId, contractEndDate);

        if (status == EmploymentStatus.Suspended)
        {
            employee.Suspend("Test", Today);
        }

        if (userId is not null)
        {
            employee.LinkUserAccount(userId);
        }

        db.Employees.Add(employee);
        await db.SaveChangesAsync();
        return employee.Id;
    }

    public static string UniqueCode() => $"T{Guid.NewGuid():N}"[..12].ToUpperInvariant();
}
