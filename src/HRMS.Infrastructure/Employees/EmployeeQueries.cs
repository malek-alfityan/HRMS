using HRMS.Domain.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Employees;

/// <summary>Conditions on employees that several modules need, each written once.</summary>
internal static class EmployeeQueries
{
    /// <summary>The employees who work now: not suspended and not gone.</summary>
    public static IQueryable<Employee> Working(this IQueryable<Employee> employees) =>
        employees.Where(e => e.EmploymentStatus == EmploymentStatus.Active || e.EmploymentStatus == EmploymentStatus.Probation);

    /// <summary>Both days included. Also those who left later.</summary>
    public static IQueryable<Employee> HiredIn(this IQueryable<Employee> employees, DateOnly from, DateOnly to) =>
        employees.Where(e => e.HireDate >= from && e.HireDate <= to);

    /// <summary>Null means every department.</summary>
    public static IQueryable<Employee> InDepartment(this IQueryable<Employee> employees, int? departmentId) =>
        departmentId is null ? employees : employees.Where(e => e.DepartmentId == departmentId);

    /// <summary>By number or name, English or Arabic. An empty text keeps everyone.</summary>
    public static IQueryable<Employee> SearchByNameOrNumber(
        this IQueryable<Employee> employees, string? search, bool orWorkEmail = false)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return employees;
        }

        var text = search.Trim();
        var arabic = WithoutLetterForms(text);
        return employees.Where(e =>
            e.EmployeeNumber.Contains(text)
            || (e.FirstNameEn + " " + e.LastNameEn).Contains(text)
            || (e.FirstNameAr + " " + e.LastNameAr)
                .Replace("أ", "ا").Replace("إ", "ا").Replace("آ", "ا").Replace("ة", "ه").Replace("ى", "ي").Contains(arabic)
            || (orWorkEmail && e.WorkEmail.Contains(text)));
    }

    // People write these letters in more than one way, so "احمد" also finds "أحمد". The query above does the same in SQL.
    private static string WithoutLetterForms(string text) =>
        text.Replace('أ', 'ا').Replace('إ', 'ا').Replace('آ', 'ا').Replace('ة', 'ه').Replace('ى', 'ي');

    /// <summary>
    /// Until the transaction of the caller ends, another request for the same employee waits here. Without it, two requests
    /// at the same moment could each miss the other and save times or leave that overlap.
    /// </summary>
    public static Task LockEmployeeAsync(this HrmsDbContext db, int employeeId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"SELECT Id FROM Employees WITH (UPDLOCK, HOLDLOCK) WHERE Id = {employeeId}", cancellationToken);
}
