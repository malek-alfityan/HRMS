namespace HRMS.Application.Common;

/// <summary>
/// General messages shown to users, in one place. The Arabic ones are in the Web project (Texts.ar.resx).
/// They never mention technical details such as tables, exceptions or SQL.
/// </summary>
public static class UserMessages
{
    public const string RecordChangedByAnotherUser =
        "This record was updated by another user after you opened it. Please reload the page, review the latest information, and try again.";

    public const string VersionRequired = "Please send the version that came with the record.";

    public const string DuplicateValue =
        "A record with the same details already exists. Please review the code, number, or email address and try again.";

    // The same text for an unknown email, a wrong password and a locked account, so it reveals nothing.
    public const string SignInFailed =
        "We could not sign you in. Please check your email address and password. After several unsuccessful attempts, access is locked for 15 minutes.";

    public const string CurrentPasswordIncorrect = "The current password is incorrect.";

    public const string NewPasswordSameAsCurrent = "The new password must be different from the current password.";

    public const string PasswordChanged = "Your password has been changed.";

    public const string DepartmentAdded = "The department has been added.";

    public const string DepartmentSaved = "The department has been saved.";

    public const string DepartmentDeleted = "The department has been deleted.";

    public const string DepartmentCodeInUse = "This code is already used by another department.";

    public const string DepartmentManagerNotInDepartment =
        "The manager must be a current employee of this department. Please choose another employee.";

    public const string DepartmentHasEmployees =
        "This department still has employees. Please transfer them to another department before making it inactive.";

    public const string DepartmentInUse =
        "This department cannot be deleted because employees or positions have been linked to it. You can make it inactive instead.";

    public const string PositionAdded = "The position has been added.";

    public const string PositionSaved = "The position has been saved.";

    public const string PositionDeleted = "The position has been deleted.";

    public const string PositionCodeInUse = "This code is already used by another position.";

    public const string PositionDepartmentNotAvailable = "This department is not available. Please choose an active department.";

    public const string PositionUsedInOtherDepartment =
        "Employees in other departments hold this position. Please choose Any department.";

    public const string PositionInUse =
        "This position cannot be deleted because employees have been linked to it. You can make it inactive instead.";

    public const string EmployeeAdded = "The employee has been added.";

    public const string EmployeeSaved = "The employee has been saved.";

    public const string WorkEmailInUse = "This work email is already used by another employee.";

    public const string HireDateNotValid = "Please enter a hire date that is no more than one year from today.";

    public const string ContractEndDateRequired = "Please enter the contract end date.";

    public const string ContractEndDateNotValid = "The contract end date must be after the hire date.";

    public const string EmployeeDepartmentNotAvailable = "This department is not available. Please choose an active department.";

    public const string EmployeePositionNotAvailable = "This position is not available in the chosen department. Please choose another position.";

    public const string EmployeeManagerNotAvailable =
        "The direct manager must be a current employee of the chosen department. Please choose another employee.";

    public const string AssignmentChanged = "The change has been saved.";

    public const string EffectiveDateInFuture = "The effective date cannot be in the future, because the change applies immediately.";

    public const string ManagerReportsToEmployee =
        "This person reports to the employee, directly or through others. Please choose another manager.";

    public const string ReportsNeedAManager = "Please choose who will manage the employees who stay in the department.";

    public const string ReportsManagerNotAvailable =
        "The new manager must be a current employee of the department. Please choose another employee.";

    public const string ContractEndDateTooFar = "Please enter a contract end date that is no more than 10 years from today.";

    public const string EmployeeActivated = "The employee is now active.";

    public const string EmployeeSuspended = "The employee has been suspended.";

    public const string ServiceEnded = "The employee's service has been ended.";

    public const string ContractRenewed = "The contract has been renewed.";

    public const string OwnStatusChange = "You cannot suspend yourself or end your own service. Please ask another HR user.";

    public const string OwnActivation = "You cannot activate your own record. Please ask another HR user.";

    public const string OwnAssignmentChange =
        "You cannot transfer or promote yourself, or choose your own direct manager. Please ask another HR user.";

    public const string OwnContractRenewal = "You cannot renew your own contract. Please ask another HR user.";

    public const string LastWorkingDayInFuture = "The last working day cannot be in the future, because the change applies immediately.";

    public const string TerminationNoteRequired = "Please enter a note. It is optional only for retirement.";

    public const string EmployeeDeleted = "The employee record has been deleted.";

    public const string EmployeeRestored = "The employee record has been restored.";

    public const string EmployeeRestoredWithoutManager =
        "The employee record has been restored without a direct manager, because the previous one is no longer available. Please choose a new manager.";

    public const string DeleteTimePassed =
        "This record can no longer be deleted because the allowed time has passed. If the employee has left the company, please end the service instead.";

    public const string OwnRecordDelete = "You cannot delete your own record. Please ask another HR Manager.";

    public const string DepartmentManagerDelete =
        "This record cannot be deleted because the employee manages a department. Please choose another department manager first.";

    public const string ManagerWithReportsDelete =
        "This record cannot be deleted because other employees report to this employee. Please choose another direct manager for them first.";

    public const string EmployeeWithRecordsDelete =
        "This record cannot be deleted because the employee has attendance or leave records. If the employee has left the company, please end the service instead.";

    public const string RestoreEmailInUse =
        "This record cannot be restored because its work email is now used by another employee.";

    public const string PhotoTooLarge = "The photo must be 2 MB or smaller.";

    public const string PhotoChooseAgain = "Please choose the photo again.";

    public const string PhotoNotSupported = "The photo must be a JPG or PNG image.";

    public const string AccountCreated = "The account has been created.";

    public const string AccountRoleChanged = "The role has been changed.";

    public const string AccountPasswordReset = "The password has been reset.";

    public const string AccountDisabled = "The account has been disabled.";

    public const string AccountEnabled = "The account has been enabled.";

    public const string AccountLinked = "The account has been linked to the new employee record.";

    public const string AccountEmailInUse =
        "An account with this email already exists. If the employee has returned to the company, open that account and link it to the new employee record.";

    public const string AccountEmailNotValid = "Please enter a valid email address.";

    public const string AccountRoleNotAvailable = "Please choose a role from the list.";

    public const string AccountNeedsEmployee =
        "Please choose an employee. Only a System Administrator or an Auditor can have an account without one.";

    public const string AccountRoleNeedsEmployee =
        "This account has no linked employee, so its role can only be System Administrator or Auditor.";

    public const string AccountEmployeeNotAvailable =
        "This employee is not available. Please choose a current employee who has no account.";

    public const string AccountLinkNotAllowed =
        "This account can be linked to another record only after the service of its current employee has ended.";

    public const string OwnAccountChange =
        "You cannot manage your own account here. To change your password, use Change password on My profile, or in the menu if you have no profile.";

    public const string LastAdministrator = "The system needs at least one active System Administrator.";

    public const string CheckedIn = "You have checked in.";

    public const string CheckedOut = "You have checked out.";

    public const string AlreadyCheckedIn = "You are already checked in.";

    public const string NotCheckedIn = "You are not checked in.";

    public const string CheckOutDayPassed =
        "You checked in on an earlier day, so you can no longer check out. Please contact Human Resources to correct it.";

    public const string AttendanceCorrected = "The attendance record has been corrected.";

    public const string AttendanceAdded = "The attendance record has been added.";

    public const string SessionInProgress = "The employee is still checked in. Please correct this record after they check out.";

    public const string CheckOutBeforeCheckIn = "The check-out time must be after the check-in time.";

    public const string CheckOutInFuture = "The check-out time cannot be in the future.";

    public const string SessionsOverlap =
        "These times overlap with another attendance record of the same day. Please review the times and try again.";

    public const string AttendanceDateInFuture = "The date cannot be in the future.";

    public const string AttendanceBeforeHireDate = "The date cannot be before the employee's hire date.";

    public const string AttendanceEmployeeNotAvailable = "This employee is not available. Please choose an employee from the list.";

    public const string WorkSettingsSaved = "The work settings have been saved.";

    public const string HolidayAdded = "The public holiday has been added.";

    public static string HolidaysAdded(int count) =>
        count == 1 ? HolidayAdded : $"{count} public holidays have been added.";

    public const string HolidayNotChosen = "Please choose at least one holiday.";

    public const string HolidaySaved = "The public holiday has been saved.";

    public const string HolidayDeleted = "The public holiday has been deleted.";

    public static string HolidayDeleteNeedsBalance(string employeeName) =>
        $"This public holiday cannot be deleted because it is part of an approved leave of {employeeName}, and the remaining balance does not cover the day.";

    public const string HolidayDateInUse =
        "One or more of these dates is already a public holiday. Please review the list and choose other dates.";

    public const string HolidayServiceNotAvailable =
        "The holiday service is not available now. Please try again later, or add the holidays yourself.";

    public const string HolidayDateNotValid = "Please enter a date from last year up to two years ahead.";

    public const string HolidayEndBeforeStart = "The last day cannot be before the first day.";

    public const string HolidayTooLong = "Up to 14 days can be added at once. Please check the dates.";

    public const string LeaveApproved = "The leave request has been approved.";

    public const string LeaveRejected = "The leave request has been rejected.";

    public const string LeaveNotWaiting = "This request is no longer waiting for your decision.";

    public const string LeaveRejectionReasonRequired = "Please enter the reason for the rejection.";

    public const string LeaveApprovalBalanceNotEnough =
        "This request cannot be approved because the employee's balance is not enough.";

    public const string LeaveApprovalDepartmentLimit =
        "This request cannot be approved because the department has reached its leave limit on one or more of these days.";

    public const string LeaveApprovalWithoutWorkingDays =
        "This request cannot be approved because all of its days are now weekends or public holidays.";

    public const string LeaveWithoutApprover =
        "Your request needs a direct manager who can approve it. Please ask for a direct manager to be assigned to you first.";

    public const string LeaveRequestSaved = "Your leave request has been saved.";

    public const string LeaveRequestCancelled = "Your leave request has been cancelled.";

    public const string LeaveTypeNotAvailable = "This leave type is not available. Please choose one from the list.";

    public const string LeaveEndBeforeStart = "The last day cannot be before the first day.";

    public const string LeaveAcrossYears =
        "A request must stay within one calendar year. Please submit a separate request for each year.";

    public const string LeaveStartTooEarly = "This date is too far in the past for this leave type.";

    public const string LeaveBeforeHireDate = "The first day cannot be before your hire date.";

    public const string LeaveTooFarAhead = "Leave can be requested up to one year ahead.";

    public const string LeaveWithoutWorkingDays = "These dates are weekends or public holidays, so no leave is needed.";

    public const string LeaveOverlap = "You already have a leave request for one or more of these days.";

    public const string LeaveBalanceMissing =
        "Your balance for the year of these dates is not available yet. Please contact Human Resources.";

    public const string LeaveBalanceNotEnough =
        "Your balance is not enough for these dates. Days in your pending requests are also counted.";

    public const string DepartmentLeaveLimit =
        "Your department has reached its leave limit on one or more of these days. Please choose other dates.";

    public const string LeaveBalancesGenerated = "The leave balances have been saved.";

    public const string LeaveBalancesChanged =
        "The summary has changed since you opened this page. Please review it and confirm again.";

    public const string LeaveTypeAdded = "The leave type has been added.";

    public const string LeaveTypeSaved = "The leave type has been saved.";

    public const string LeaveTypeDeleted = "The leave type has been deleted.";

    public const string LeaveTypeNameInUse = "This name is already used by another leave type.";

    public const string LeaveTypeBalanceFixed =
        "This cannot be changed because the leave type already has balances or requests. You can make the type inactive and add a new one.";

    public const string LeaveTypeInUse =
        "This leave type cannot be deleted because it already has balances or requests. You can make it inactive instead.";

    public const string UnexpectedErrorTitle = "Something went wrong";

    public const string UnexpectedError =
        "We were unable to complete your request. Please try again. If the problem continues, contact your system administrator and provide the reference number below.";

    public const string RequestNotCompletedTitle = "Request not completed";

    public const string InvalidRequest =
        "Your request could not be processed. Please refresh the page and try again.";

    public const string TooManyRequestsTitle = "Too many requests";

    public const string TooManyRequests = "Too many requests were sent in a short time. Please wait one minute and try again.";

    public const string SignInRequiredTitle = "Sign-in required";

    public const string SignInRequired = "Please sign in and try again.";

    public const string PasswordChangeRequiredTitle = "Password change required";

    public const string PasswordChangeRequired = "You must change your password first.";

    public const string AccessDeniedTitle = "Access denied";

    public const string AccessDenied =
        "You do not have permission to view this page or perform this action. If you believe you should have access, contact your system administrator.";

    public const string NotFoundTitle = "Page not found";

    public const string NotFound =
        "The page or record you requested could not be found. It may have been moved or removed.";
}
