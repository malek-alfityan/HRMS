# Security

What protects the system, where it is in the code, and which test proves it. Reviewed in Phase 8 (28 December 2026)
against section 8 of the requirements.

## Controls

| Area | What we do | Where | Tests |
| --- | --- | --- | --- |
| Authentication | ASP.NET Core Identity with hashed passwords of 8 characters or more. 5 wrong passwords lock the account for 15 minutes. An unknown email, a wrong password and a locked account get the same message and take the same time. | `AccountService`, `DependencyInjection` | `AccountTests` |
| Authorization | Closed by default. Every page and API address asks for a permission, and every record is checked against the user (see IDOR). | `Program`, `Permissions`, `EmployeeAccess` | `PageSecurityTests`, `PermissionTests` |
| CSRF | Every request that changes data needs the anti-forgery token, the API too. | `Program` | `PageSecurityTests` |
| XSS | Razor encodes every value, `Html.Raw` is not used, and the browser runs scripts from our own files only (Content-Security-Policy). | `SecurityHeaders` | `SecurityHeaderTests` |
| SQL injection | EF Core sends every value as a parameter, also in the 3 places with written SQL (`ExecuteSqlAsync`). | Infrastructure | |
| Secrets | User secrets on a developer machine, environment variables on a server. None are in Git. | `docs/decisions/0005`, `README.md` | |
| HTTPS | HTTP is redirected to HTTPS, with HSTS outside Development. | `Program` | |
| Cookies | Secure, HttpOnly and SameSite=Lax. The session ends after 8 hours without use. | `DependencyInjection` | `SecurityHeaderTests` |
| Rate limiting | See below. | `RateLimits` | `RateLimitTests` |
| File uploads | Photos only: JPG or PNG by their content, 2 MB at most, a random name, in a folder that no address leads to. | `PhotoStore` | `EmployeeServiceTests`, `EmployeeFormTests` |
| Audit | Changes are recorded with every save. No page changes or deletes entries, and private values are `[hidden]`. On a server the database refuses it too: the account of the site cannot update or delete `AuditLogs`. | `AuditTrail`, `docs/deployment/database-account.sql` | `AuditTrailTests`, `AuditLogTests`, `DatabaseAccountTests` |
| Privacy | The Admin does not see employee data. Pages, files and API answers with personal data are not kept by the browser (`no-store`). | `Permissions`, `SecurityHeaders` | `PermissionTests`, `SecurityHeaderTests` |
| Errors | The user sees a general message and a reference number. The details are only in the logs. On a Windows server, warnings and errors are kept in the Windows Event Log. | `ErrorController`, `Program` | `ErrorHandlingTests`, `ApiErrorTests` |
| Host name | In Production the site does not start until `AllowedHosts` holds its name, and it refuses requests with another name. | `HostNames` | `HostNamesTests` |
| First accounts | `--setup` asks for temporary passwords without showing or keeping them, and works only while there are no accounts. | `SetupCommand` | `SetupCommandTests` |
| Dependencies | See below. | `Directory.Packages.props` | |

## Rate limiting

| What | Limit | Counted for |
| --- | --- | --- |
| Sending the sign-in and change-password forms | 20 a minute | each computer (IP address) |
| The whole API | 100 a minute | each user, or each computer for a visitor |

- More requests get the answer 429 with a clear message, and `Retry-After` says how long to wait.
- The lockout protects one account from many passwords. The limit stops one computer from trying a password on many accounts.
- The numbers are in `Hrms:RateLimits`. Refused requests are in the logs, not in the audit log, so an attack cannot fill it.
- The count is in memory: it starts again when the site restarts, and it is for one server.
- Behind a proxy or load balancer, all users would seem to come from one address. IIS on the same server is not affected.

## IDOR: changing the number in the address

A record outside the scope of the user answers 404, the same as a record that does not exist.

| Record | Who may open it | Test |
| --- | --- | --- |
| Employee profile and photo | HR and the Auditor, the direct manager, the employee | `EmployeePagesTests`, `EmployeeFormTests`, `EmployeesApiTests` |
| Own leave request (view, edit, cancel) | The owner only, not even HR | `LeaveRequestPagesTests`, `LeaveRequestsApiTests` |
| Leave request to decide on | The people who may decide, or decided before; never the owner | `LeaveApprovalTests` |
| Attendance record and its correction | As for the profile; the correction has its own rules | `AttendancePagesTests` |
| Notification | The receiver only | `NotificationTests` |
| Audit entry | By role; the HR Manager does not see accounts and sign-ins | `AuditLogTests` |

Departments, positions, leave types, holidays and user accounts belong to nobody, so the permission of the page is enough.

## Dependencies

Checked on 28 December 2026: no known vulnerabilities in the NuGet packages, also the indirect ones, or in Bootstrap 5.3.3,
jQuery 3.7.1 and jQuery Validation 1.21.0. NuGet checks again with every restore, and a warning stops the build
(`TreatWarningsAsErrors`). To check by hand:

```
dotnet list HRMS.slnx package --vulnerable --include-transitive
```

`xunit` 2 is marked as replaced by version 3. It is used in tests only and has no known vulnerability.

## Found and fixed in this review

- There was no limit on the number of requests.
- There was no Content-Security-Policy, and most answers were missing the other headers.
- API answers and CSV files with personal data could stay in the browser.
- An HR user could renew their own contract, transfer or promote themselves, and confirm their own probation.

## Still open

- Two-factor sign-in is optional in the requirements and is not built.
