using System.Globalization;

using HRMS.Application.Identity.Contracts;
using HRMS.Application.Reporting;
using HRMS.Domain.Audit;
using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;

using static HRMS.Web.Localization.Texts;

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
            return T(title);
        }

        return Verb(entry) is { } verb ? T($"{{0}} {verb}", RecordKind(entry)) : entry.Action;
    }

    public static string Actor(AuditEntry entry) =>
        entry.Actor ?? (entry.Source == AuditSource.System ? T("System") : T("Unknown"));

    /// <summary>Names stay as they are stored, except the title of a report, which is one of our own texts.</summary>
    public static string Record(AuditEntry entry) => entry.EntityName == "Report" ? T(entry.Record!) : entry.Record ?? T("None");

    public static string Outcome(AuditOutcome outcome) => outcome == AuditOutcome.Success ? T("Done") : T("Failed");

    public static string Source(AuditSource source) => source switch
    {
        AuditSource.Web => T("Website"),
        AuditSource.Api => T("API"),
        _ => T("System"),
    };

    /// <summary>The changed fields by name, or only how many when there are more than three.</summary>
    public static string ChangedFields(AuditEntry entry) => entry.Changes.Count switch
    {
        0 => T("None"),
        <= MostFieldsNamed => string.Join(T(", "), entry.Changes.Select(change => Field(entry, change.Field))),
        var count => T("{0} fields", count),
    };

    public static string Field(AuditEntry entry, string field) =>
        field == "ManagerEmployeeId"
            ? entry.EntityName == "Department" ? T("Department head") : T("Manager")
            : FieldTitles.TryGetValue(field, out var title) ? T(title) : DisplayText.ToWords(field);

    public static string Value(AuditFieldChange change, string? value)
    {
        if (value is null)
        {
            return T("None");
        }

        if (change.IsHidden)
        {
            return T("Hidden");
        }

        return (change.Field, value) switch
        {
            (_, "true") => T("Yes"),
            (_, "false") => T("No"),
            (_, nameof(LeaveRequestStatus.PendingManager)) => T("Waiting for manager"),
            (_, nameof(LeaveRequestStatus.PendingHr)) => T("Waiting for HR"),
            ("Role", _) => DisplayText.ToRoleText(value),
            _ when EnumFields.Contains(change.Field) => DisplayText.ToWords(value),
            _ when DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) => date.ToText(),
            _ when TimeOnly.TryParseExact(value, "HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) => time.ToText(),
            _ when DateTime.TryParseExact(value, "s", CultureInfo.InvariantCulture, DateTimeStyles.None, out var moment) => moment.ToText(),
            _ => value,
        };
    }

    /// <summary>One line of the recent HR activity, for example "Rana Haddad approved the leave of Maha Odeh".</summary>
    public static string Sentence(AuditEntry entry)
    {
        var verb = Verb(entry);
        var isChange = verb == "changed";

        // Whole sentences, because the words of an Arabic sentence come in another order.
        var sentence = (entry.EntityName, NewStatus(entry)) switch
        {
            ("LeaveRequest", _) when verb == "added" => "{0} requested leave for {1}",
            ("LeaveRequest", nameof(LeaveRequestStatus.Approved)) => "{0} approved the leave of {1}",
            ("LeaveRequest", nameof(LeaveRequestStatus.Rejected)) => "{0} rejected the leave of {1}",
            ("LeaveRequest", nameof(LeaveRequestStatus.Cancelled)) => "{0} cancelled the leave of {1}",
            ("LeaveRequest", nameof(LeaveRequestStatus.PendingHr)) => "{0} passed the leave of {1} to HR",
            ("LeaveRequest", _) => $"{{0}} {verb} the leave of {{1}}",
            ("Employee", nameof(EmploymentStatus.Suspended)) when isChange => "{0} suspended {1}",
            ("Employee", nameof(EmploymentStatus.Terminated)) when isChange => "{0} ended the service of {1}",
            ("Employee", not null) when isChange => "{0} changed the status of {1}",
            ("Employee", _) => $"{{0}} {verb} {{1}}",
            ("PublicHoliday", _) => $"{{0}} {verb} the holiday {{1}}",
            _ => $"{{0}} {verb} the {{2}} {{1}}",
        };

        return T(sentence, Actor(entry), Record(entry), RecordKind(entry).ToLowerInvariant());
    }

    private static string? NewStatus(AuditEntry entry) =>
        entry.Changes.FirstOrDefault(change => change.Field is "Status" or "EmploymentStatus")?.New;

    private static string RecordKind(AuditEntry entry) => entry.EntityName switch
    {
        "AttendanceSession" => T("Attendance record"),
        "WorkSettings" => T("Work settings"),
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
