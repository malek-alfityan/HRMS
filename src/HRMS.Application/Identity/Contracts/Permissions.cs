namespace HRMS.Application.Identity.Contracts;

/// <summary>
/// What each role may do: the approved role-permission matrix, in one place.
/// Pages ask for a permission, never for a role, so a change to the matrix is a change to this file only.
/// </summary>
public static class Permissions
{
    public const string ManageUsers = "Users.Manage";

    /// <summary>Open the employee pages. Which employees appear there is decided by the two permissions below.</summary>
    public const string ViewEmployees = "Employees.View";

    /// <summary>See every employee. Without it a user sees only their own record.</summary>
    public const string ViewAllEmployees = "Employees.ViewAll";

    /// <summary>See the employees who report directly to this user, besides their own record.</summary>
    public const string ViewDirectReports = "Employees.ViewDirectReports";

    public const string EditEmployees = "Employees.Edit";

    /// <summary>Delete and restore.</summary>
    public const string DeleteEmployees = "Employees.Delete";

    /// <summary>Departments and positions.</summary>
    public const string ManageOrganization = "Organization.Manage";

    /// <summary>Fix the times of a session or add a forgotten one. The direct manager of an HR user can too: see CorrectionScope.</summary>
    public const string CorrectAttendance = "Attendance.Correct";

    /// <summary>Work hours and weekend.</summary>
    public const string ManageWorkSettings = "Attendance.ManageSettings";

    /// <summary>Public holidays, leave types and balances.</summary>
    public const string ManageLeavePolicies = "Leave.ManagePolicies";

    /// <summary>Request leave for oneself, and see, edit and cancel one's own requests.</summary>
    public const string RequestLeave = "Leave.Request";

    /// <summary>Open the approval pages. Which requests appear there is decided by LeaveApprovers.</summary>
    public const string ApproveLeave = "Leave.Approve";

    /// <summary>Decide for HR, after the direct manager.</summary>
    public const string ApproveLeaveAsHr = "Leave.ApproveAsHr";

    /// <summary>The dashboard and the reports about employees and attendance. Whose data they show is decided by ReportScope.</summary>
    public const string ViewReports = "Reports.View";

    /// <summary>The reports about leave. An HR Officer does not have them.</summary>
    public const string ViewLeaveReports = "Reports.ViewLeave";

    /// <summary>Open the audit log. Which entries and values appear there is decided by the two permissions below.</summary>
    public const string ViewAuditLog = "Audit.View";

    /// <summary>See the entries about user accounts, sign-ins and refused pages.</summary>
    public const string ViewAccountAudit = "Audit.ViewAccounts";

    /// <summary>See the old and new values of HR records. The Admin sees only that a record changed.</summary>
    public const string ViewHrAuditValues = "Audit.ViewHrValues";

    private static readonly Dictionary<string, string[]> RolesByPermission = new()
    {
        [ManageUsers] = [Roles.SystemAdministrator],
        [ViewEmployees] = [Roles.HRManager, Roles.HROfficer, Roles.DepartmentManager, Roles.Employee, Roles.Auditor],
        [ViewAllEmployees] = [Roles.HRManager, Roles.HROfficer, Roles.Auditor],
        [ViewDirectReports] = [Roles.DepartmentManager],
        [EditEmployees] = [Roles.HRManager, Roles.HROfficer],
        [DeleteEmployees] = [Roles.HRManager],
        [ManageOrganization] = [Roles.HRManager],
        [CorrectAttendance] = [Roles.HRManager, Roles.HROfficer],
        [ManageWorkSettings] = [Roles.SystemAdministrator],
        [ManageLeavePolicies] = [Roles.HRManager],
        [RequestLeave] = [Roles.HRManager, Roles.HROfficer, Roles.DepartmentManager, Roles.Employee],
        [ApproveLeave] = [Roles.HRManager, Roles.HROfficer, Roles.DepartmentManager],
        [ApproveLeaveAsHr] = [Roles.HRManager, Roles.HROfficer],
        [ViewReports] = [Roles.HRManager, Roles.HROfficer, Roles.DepartmentManager, Roles.Auditor],
        [ViewLeaveReports] = [Roles.HRManager, Roles.DepartmentManager, Roles.Auditor],
        [ViewAuditLog] = [Roles.SystemAdministrator, Roles.HRManager, Roles.Auditor],
        [ViewAccountAudit] = [Roles.SystemAdministrator, Roles.Auditor],
        [ViewHrAuditValues] = [Roles.HRManager, Roles.Auditor],
    };

    public static IReadOnlyCollection<string> All => RolesByPermission.Keys;

    /// <summary>The roles that have this permission. An unknown permission is a mistake in the code, so it throws.</summary>
    public static IReadOnlyList<string> RolesWith(string permission) => RolesByPermission[permission];
}
