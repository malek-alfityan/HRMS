namespace HRMS.Application.Identity.Contracts;

/// <summary>
/// The six roles from the requirements. Every user has exactly one role.
/// Use these constants everywhere (authorization, seeding) instead of typing role names.
/// </summary>
public static class Roles
{
    public const string SystemAdministrator = "SystemAdministrator";
    public const string HRManager = "HRManager";
    public const string HROfficer = "HROfficer";
    public const string DepartmentManager = "DepartmentManager";
    public const string Employee = "Employee";
    public const string Auditor = "Auditor";

    public static IReadOnlyList<string> All { get; } =
        [SystemAdministrator, HRManager, HROfficer, DepartmentManager, Employee, Auditor];

    /// <summary>
    /// These two only use the system. The pages of every other role need the employee record of the user.
    /// </summary>
    public static bool CanHaveNoEmployee(string role) => role is SystemAdministrator or Auditor;

    /// <summary>The role as shown to users, for example "HR Manager".</summary>
    public static string DisplayName(string role) => role switch
    {
        SystemAdministrator => "System Administrator",
        HRManager => "HR Manager",
        HROfficer => "HR Officer",
        DepartmentManager => "Department Manager",
        _ => role,
    };
}
