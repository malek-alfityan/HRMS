using System.Globalization;

using HRMS.Application.Identity.Contracts;
using HRMS.Application.Reporting;
using HRMS.Domain.Audit;
using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;

namespace HRMS.Web.Models;

/// <summary>The audit log in words: it stores names from the code, such as "Employee.Updated" and "HireDate".</summary>
public static class AuditText
{
    private const int MostFieldsNamed = 3;

    private static readonly Dictionary<string, string> AccountActions = new()
    {
        ["Auth.LoginSucceeded"] = "Signed in",
        ["Auth.LoginFailed"] = "Sign-in failed",
        ["Auth.LoginBlocked"] = "Sign-in refused",
        ["Auth.LoggedOut"] = "Signed out",
        ["Auth.PasswordChanged"] = "Password changed",
        ["Auth.PasswordChangeFailed"] = "Password change failed",
        ["Auth.AccessDenied"] = "Page refused",
        ["User.Created"] = "User account added",
        ["User.RoleChanged"] = "Role changed",
        ["User.PasswordReset"] = "Password reset",
        ["User.Disabled"] = "User account disabled",
        ["User.Enabled"] = "User account enabled",
        ["User.Linked"] = "User account moved to a new record",
    };

    // Only the names that do not read well by themselves.
    private static readonly Dictionary<string, string> FieldTitles = new()
    {
        ["FirstNameEn"] = "First name",
        ["LastNameEn"] = "Last name",
        ["FirstNameAr"] = "First name (Arabic)",
        ["LastNameAr"] = "Last name (Arabic)",
        ["NameEn"] = "Name",
        ["NameAr"] = "Name (Arabic)",
        ["TitleEn"] = "Title",
        ["TitleAr"] = "Title (Arabic)",
        ["EmployeeId"] = "Employee",
        ["DepartmentId"] = "Department",
        ["PositionId"] = "Position",
        ["LeaveTypeId"] = "Leave type",
        ["IdentityUserId"] = "User account",
        ["PhotoPath"] = "Photo",
        ["CheckInUtc"] = "Check-in",
        ["CheckOutUtc"] = "Check-out",
        ["SubmittedAtUtc"] = "Submitted",
        ["IsActive"] = "Active",
        ["IsPaid"] = "Paid",
        ["IsProrated"] = "Prorated",
        ["IsLate"] = "Late",
        ["IsOutsideWorkHours"] = "Outside work hours",
        ["IsLimitedByProbation"] = "Limited by probation",
    };

    private static readonly HashSet<string> EnumFields =
        ["Status", "EmploymentStatus", "StatusBefore", "EmploymentType", "TerminationReason", "Source"];

    public static string Title(AuditEntry entry)
    {
        if (AccountActions.TryGetValue(entry.Action, out var title))
        {
            return title;
        }

        return Verb(entry) is { } verb ? $"{RecordKind(entry)} {verb}" : entry.Action;
    }

    public static string Actor(AuditEntry entry) =>
        entry.Actor ?? (entry.Source == AuditSource.System ? "System" : "Unknown");

    public static string Outcome(AuditOutcome outcome) => outcome == AuditOutcome.Success ? "Done" : "Failed";

    public static string Source(AuditSource source) => source switch
    {
        AuditSource.Web => "Website",
        AuditSource.Api => "API",
        _ => "System",
    };

    /// <summary>The changed fields by name, or only how many when there are more than three.</summary>
    public static string ChangedFields(AuditEntry entry) => entry.Changes.Count switch
    {
        0 => "None",
        <= MostFieldsNamed => string.Join(", ", entry.Changes.Select(change => Field(entry, change.Field))),
        var count => $"{count} fields",
    };

    public static string Field(AuditEntry entry, string field) =>
        field == "ManagerEmployeeId"
            ? entry.EntityName == "Department" ? "Department head" : "Manager"
            : FieldTitles.GetValueOrDefault(field) ?? DisplayText.ToWords(field);

    public static string Value(AuditFieldChange change, string? value)
    {
        if (value is null)
        {
            return "None";
        }

        if (change.IsHidden)
        {
            return "Hidden";
        }

        return (change.Field, value) switch
        {
            (_, "true") => "Yes",
            (_, "false") => "No",
            (_, nameof(LeaveRequestStatus.PendingManager)) => "Waiting for manager",
            (_, nameof(LeaveRequestStatus.PendingHr)) => "Waiting for HR",
            ("Role", _) => Roles.DisplayName(value),
            _ when EnumFields.Contains(change.Field) => DisplayText.ToWords(value),
            _ when DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) => date.ToShortText(),
            _ when TimeOnly.TryParseExact(value, "HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) => time.ToText(),
            _ when DateTime.TryParseExact(value, "s", CultureInfo.InvariantCulture, DateTimeStyles.None, out var moment) => moment.ToText(),
            _ => value,
        };
    }

    /// <summary>One line of the recent HR activity, for example "Rana Haddad approved the leave of Maha Odeh".</summary>
    public static string Sentence(AuditEntry entry) => $"{Actor(entry)} {What(entry)}";

    private static string What(AuditEntry entry)
    {
        var verb = Verb(entry);
        var isChange = verb == "changed";

        return (entry.EntityName, NewStatus(entry)) switch
        {
            ("LeaveRequest", _) when verb == "added" => $"requested leave for {entry.Record}",
            ("LeaveRequest", nameof(LeaveRequestStatus.Approved)) => $"approved the leave of {entry.Record}",
            ("LeaveRequest", nameof(LeaveRequestStatus.Rejected)) => $"rejected the leave of {entry.Record}",
            ("LeaveRequest", nameof(LeaveRequestStatus.Cancelled)) => $"cancelled the leave of {entry.Record}",
            ("LeaveRequest", nameof(LeaveRequestStatus.PendingHr)) => $"passed the leave of {entry.Record} to HR",
            ("LeaveRequest", _) => $"{verb} the leave of {entry.Record}",
            ("Employee", nameof(EmploymentStatus.Suspended)) when isChange => $"suspended {entry.Record}",
            ("Employee", nameof(EmploymentStatus.Terminated)) when isChange => $"ended the service of {entry.Record}",
            ("Employee", not null) when isChange => $"changed the status of {entry.Record}",
            ("Employee", _) => $"{verb} {entry.Record}",
            ("PublicHoliday", _) => $"{verb} the holiday {entry.Record}",
            _ => $"{verb} the {RecordKind(entry).ToLowerInvariant()} {entry.Record}",
        };
    }

    private static string? NewStatus(AuditEntry entry) =>
        entry.Changes.FirstOrDefault(change => change.Field is "Status" or "EmploymentStatus")?.New;

    private static string RecordKind(AuditEntry entry) => entry.EntityName switch
    {
        "AttendanceSession" => "Attendance record",
        "WorkSettings" => "Work settings",
        var name => DisplayText.ToWords(name),
    };

    private static string? Verb(AuditEntry entry) => entry.Action[(entry.Action.IndexOf('.') + 1)..] switch
    {
        "Created" => "added",
        "Updated" => "changed",
        "Deleted" => "deleted",
        "Restored" => "restored",
        "Exported" => "exported",
        _ => null,
    };
}
