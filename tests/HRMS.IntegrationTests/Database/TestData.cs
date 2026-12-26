using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;
using HRMS.Domain.Organization;

using Microsoft.EntityFrameworkCore;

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

    public static async Task AddLeaveAsync(
        this TestDatabase database, int employeeId, DateOnly start, DateOnly end, bool isApproved, bool hasManager = false)
    {
        await using var db = database.CreateContext();
        var type = LeaveType.Create($"Type {UniqueCode()}", null, true, false, 0, false);
        db.LeaveTypes.Add(type);
        await db.SaveChangesAsync();
        var request = LeaveRequest.Submit(employeeId, type.Id, start, end, 1, null, DateTime.UtcNow, hasManager);
        if (isApproved)
        {
            request.ApproveByHr(await database.AddEmployeeAsync(await database.AddHomeAsync()), null, DateTime.UtcNow);
        }

        db.LeaveRequests.Add(request);
        await db.SaveChangesAsync();
    }

    public static async Task EndServiceAsync(this TestDatabase database, int employeeId)
    {
        await using var db = database.CreateContext();
        var employee = await db.Employees.Include(e => e.History).SingleAsync(e => e.Id == employeeId);
        employee.Terminate(employee.HireDate.AddDays(30), TerminationReason.Resignation, "Test");
        await db.SaveChangesAsync();
    }

    public static async Task DeleteEmployeeAsync(this TestDatabase database, int employeeId)
    {
        await using var db = database.CreateContext();
        db.Employees.Remove(await db.Employees.SingleAsync(e => e.Id == employeeId));
        await db.SaveChangesAsync();
    }

    public static string UniqueCode() => $"T{Guid.NewGuid():N}"[..12].ToUpperInvariant();
}
