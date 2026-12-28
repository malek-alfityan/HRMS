# Acceptance checklist

Every requirement of the software requirements specification (version 1.0), where to see it, and the tests that prove it.
Checked on 28 December 2026: 694 automated tests pass (172 unit, 508 integration, 14 architecture), and the installation on a new
Windows machine passes its 17 checks.

**Done** means built and covered by a test, unless the table says how else it was checked. What was left out is in
[Not built](#not-built).

## Functional requirements

### FR-01 Authentication and access control

| Requirement | Status | Where to see it | Tests |
| --- | --- | --- | --- |
| Login and logout | Done | Sign-in page, Sign out in the menu | `AccountTests` |
| Change password | Done | My profile | `AccountTests` |
| Password reset | Done by the Admin | User accounts > Reset password gives a temporary password that must be changed | `UserAccountTests` |
| Activate and deactivate users, assign roles, manage users | Done | User accounts | `UserAccountTests` |
| Pages and API are protected on the server | Done | `Program`, `Permissions` | `PageSecurityTests`, `PermissionTests` |
| Access-denied page and correct status codes | Done | Open a page of another role | `PermissionTests`, `ApiErrorTests` |
| The six roles | Done | [Matrix](decisions/0002-roles-and-permissions.md) | `PermissionsTests` |
| Two-factor sign-in (optional) | Not built | | |

### FR-02 Employees

| Requirement | Status | Where to see it | Tests |
| --- | --- | --- | --- |
| Create, view, update | Done | Employees | `EmployeeFormTests`, `EmployeeServiceTests` |
| Search by number, name, email, department and status; order and pages | Done | Employees | `EmployeeDirectoryTests` |
| Soft delete and restore | Done | Delete on the profile, Deleted employees | `EmployeeDeletionTests` |
| All fields, with photo | Done | Add employee | `EmployeeFormTests` |
| Supporting documents (optional) | Not built | | |
| Unique employee number | Done | The system gives it | `EmployeeServiceTests`, `EmployeePersistenceTests` |
| Required fields, and wrong department, position or manager refused | Done | Add employee | `EmployeeTests`, `EmployeeServiceTests` |
| Former and deleted employees are not in the normal list | Done | Employees | `EmployeeDirectoryTests`, `EmployeePersistenceTests` |
| History stays available | Done | Employment history on the profile | `EmployeeDirectoryTests`, `EmployeeStoryTests` |
| Private information only for those who may see it | Done | `EmployeeAccess` | `EmployeeAccessTests`, `EmployeesApiTests` |

### FR-03 and FR-04 Departments and positions

| Requirement | Status | Where to see it | Tests |
| --- | --- | --- | --- |
| Create, edit, activate, deactivate, search and filter | Done | Departments, Positions | `DepartmentPagesTests`, `PositionPagesTests` |
| Department manager | Done | Edit department | `DepartmentServiceTests` |
| Employees of a department | Done | The number of employees opens the list | `EmployeePagesTests` |
| A used department or position cannot be deleted | Done | Delete | `DepartmentServiceTests`, `PositionServiceTests` |
| Unique code, grade, optional department | Done | Edit position | `PositionServiceTests`, `PositionTests` |
| A change does not erase history | Done | Transfer or promote adds a row | `EmployeeAssignmentsTests`, `EmployeeTransferTests` |

### FR-05 Attendance

| Requirement | Status | Where to see it | Tests |
| --- | --- | --- | --- |
| Check-in and check-out | Done | Home | `HomeAttendanceTests`, `MyAttendanceTests` |
| List by employee, dates and department | Done | Attendance | `AttendancePagesTests` |
| Missing and invalid records | Done | Filter "Missing check-out"; the employee, the manager and HR are notified | `NotificationTests`, `AttendancePagesTests` |
| Worked hours | Done | Home, Attendance summary | `MyAttendanceTests`, `AttendanceReportTests` |
| Correction with audit | Done | Correct, with a required reason | `AttendancePagesTests` |

The rules that had to be defined first: times are stored in UTC and shown in company time; a session belongs to one day, so there are
no night shifts; two sessions of one person cannot overlap; a forgotten check-out is marked and never guessed; hours are counted
in minutes without rounding.

### FR-06 Leave

| Requirement | Status | Where to see it | Tests |
| --- | --- | --- | --- |
| Leave types that can be changed | Done | Leave types | `LeaveTypePagesTests` |
| Submit, edit, cancel, own history | Done | Home, My leave requests | `LeaveRequestPagesTests`, `MyLeaveRequestsTests` |
| Approve or reject, by the manager and then HR | Done | Leave approvals | `LeaveApprovalTests` |
| Decisions and comments are kept | Done | The request | `LeaveApprovalTests` |
| Balances | Done | Leave balances, My profile | `LeaveBalanceGenerationTests`, `LeaveBalancePagesTests` |
| Overlap, and end before start, refused | Done | Request leave | `MyLeaveRequestsTests`, `LeaveRequestTests` |
| Weekends and public holidays are not counted | Done | Work settings, Public holidays | `MyLeaveRequestsTests`, `HolidayLeaveTests` |
| Partial days (if required) | Not built | | |
| No decision without permission, no second decision, no conflicting change | Done | | `LeaveApprovalTests`, `LeaveRequestTests` |

### FR-07 Dashboard and reports

| Requirement | Status | Where to see it | Tests |
| --- | --- | --- | --- |
| The seven indicators | Done | Dashboard | `DashboardTests`, `AuditLogTests` |
| Only the numbers the user may see | Done | A manager sees their team | `DashboardTests` |
| Employee directory, by department and position, new hires | Done | Reports | `EmployeeReportTests` |
| Attendance summary | Done | Reports | `AttendanceReportTests` |
| Leave history, and approvals and rejections | Done | Reports | `LeaveReportTests` |
| Audit history | Done | Audit log | `AuditLogTests` |
| Filters, order and pages | Done | Above each report | `EmployeeReportTests`, `LeaveReportTests` |
| One definition for each number | Done | [Definitions](decisions/0003-report-definitions.md) | `DashboardTests` compares them |
| CSV files (optional) | Done | Export CSV | `ReportExportTests` |

### FR-08 and FR-09 Audit log and soft delete

| Requirement | Status | Where to see it | Tests |
| --- | --- | --- | --- |
| All listed actions are recorded, with who, what, when, old and new values | Done | Audit log | `AuditTrailTests`, `AccountTests`, `PermissionTests` |
| No passwords or private values in it | Done | They show `[hidden]` | `AuditTrailTests` |
| Entries cannot be changed | Done | `deploy/database-account.sql` | `AuditingRulesTests`, `DatabaseAccountTests` |
| Separate from the application logs | Done | Table `AuditLogs`; the logs go to the Windows Event Log | |
| Deleted records are hidden, can be restored, and both are audited | Done | [Deletion policy](decisions/0001-deletion-policy.md) | `AuditingRulesTests`, `EmployeeDeletionTests` |
| Unique values and deleted records | Done | [Database design](database-design.md) | `EmployeeDeletionTests`, `DepartmentServiceTests` |
| Permanent deletion only by an approved process | Done: there is no way to do it | | `AuditingRulesTests` |

### FR-10 English and Arabic

| Requirement | Status | Where to see it | Tests |
| --- | --- | --- | --- |
| Language button, right-to-left and left-to-right | Done | Next to the bell | `LanguageTests` |
| Everything is translated, in resource files | Done | `Texts.ar.resx` | `ArabicTextTests` |
| Dates, numbers, Arabic names | Done | [Decision](decisions/0006-languages.md) | `LanguageTests` |
| Searching and sorting Arabic, as a written policy | Done | [Decision](decisions/0006-languages.md) | `LanguageTests` |
| Desktop and mobile in both languages | Done | Checked by eye in a browser, at the width of a phone and of a computer | |

### FR-11 REST API and outside service

| Requirement | Status | Where to see it | Tests |
| --- | --- | --- | --- |
| The eight addresses | Done | [API](api-specification.md) | `EmployeesApiTests`, `EmployeeChangesApiTests`, `DepartmentsApiTests`, `LeaveRequestsApiTests` |
| Validation, status codes, Problem Details | Done | [API](api-specification.md) | `ApiErrorTests` |
| Authorization of its own, not only of the pages | Done | | `EmployeesApiTests`, `LeaveRequestsApiTests` |
| Documentation | Done | `/swagger` in Development | `DepartmentsApiTests` |
| Outside service with time limit and safe failure | Done | Public holidays > Suggested holidays | `HolidaySuggestionsTests`, `SuggestedHolidaysTests` |

## Acceptance checklist (section 14)

| Criterion | Status | Proof |
| --- | --- | --- |
| Solution builds and runs using documented instructions | Done | [README](../README.md) |
| Module boundaries and dependency rules are documented and enforced | Done | [Architecture](architecture.md), `ModuleBoundaryTests`, `LayerDependencyTests` |
| Controllers do not contain core business workflows | Done | They only call use cases; `LayerDependencyTests` keeps EF Core out |
| Domain and application logic are separated from persistence | Done | `LayerDependencyTests` |
| Authorized users can create, view, update and soft-delete employees | Done | FR-02 |
| Department and position relationships are validated | Done | `EmployeeServiceTests`, `EmployeeAssignmentsTests` |
| Employee lists support search, filters, sorting and pagination | Done | `EmployeeDirectoryTests` |
| Leave requests follow the defined approval workflow | Done | `LeaveApprovalTests` |
| Attendance rules handle the agreed date and time scenarios | Done | `MyAttendanceTests` |
| Users cannot access functions outside their roles and records | Done | `PermissionTests`, and the IDOR table in [Security](security.md) |
| Important changes create audit entries | Done | `AuditTrailTests` |
| Soft-deleted records are excluded from normal queries and reports | Done | `AuditingRulesTests`, `EmployeePersistenceTests` |
| Sensitive values are not in logs or source control | Done | `AuditTrailTests`, `HolidaySuggestionsTests` |
| API returns correct status codes and validation errors | Done | `ApiErrorTests` |
| External API failures do not crash the application | Done | `SuggestedHolidaysTests` |
| English and Arabic interfaces work, with RTL and LTR | Done | `LanguageTests`, `ArabicTextTests` |
| API enforces authorization independently of the UI | Done | `EmployeesApiTests` |
| Unit, integration and architecture tests pass | Done | `dotnet test HRMS.slnx` |
| Migrations work on a clean database | Done | Every test run creates a new database from them |
| README, ER diagram, API documentation and deployment instructions | Done | [README](../README.md), [Database](database-design.md), [API](api-specification.md), [Deployment](deployment.md) |
| The main workflows are demonstrated and the architecture is explained | At the handover | [Architecture](architecture.md), [User guide](user-guide.md) |

## Not built

| Item | In the requirements | Why | Until then |
| --- | --- | --- | --- |
| Two-factor sign-in | Optional | Not in the agreed scope | Lockout after 5 wrong passwords, and a limit for each computer |
| Supporting documents of an employee | Optional | Postponed; needs rules about who may read which document | Photos only |
| Partial days of leave | If required | Not required by the agreed leave rules | Full days |
| Password reset by email | Only "password reset" is asked for | The system sends no email | The Admin gives a temporary password |
| Permanent erasure of old data | Only with an approved policy | The company has no retention policy yet | Nothing is erased |

## Different from the suggested design

| Suggested | Built | Why |
| --- | --- | --- |
| `Areas` in Web and a project `HRMS.Modules` | A folder for each module in every layer | The specification allows it, and it avoids more projects |
| `ApproverEmployeeId` in the leave request | Table `LeaveApprovals` | There are two decisions, each with its own person, date and comment |
| One attendance record a day | `AttendanceSessions`, several a day | An employee may go out and come back |
| Unique values and dashboard numbers as unit tests | Integration tests on a real SQL Server | The database does this work, so a test without it would prove little |

## Not tried

- A certificate of a real certificate authority, and the script that stores the key of the holiday service on a server. The trial
  installation uses its own certificate and no key.
