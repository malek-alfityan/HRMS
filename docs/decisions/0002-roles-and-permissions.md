# 0002: Roles and permissions

Status: accepted (Phase 4)

## Decision

- A user has exactly one role. Pages ask for a permission, not a role:
  `[Authorize(Policy = Permissions.EditEmployees)]`.
- The matrix lives in `HRMS.Application/Identity/Contracts/Permissions.cs` and is checked cell by cell in the unit tests.
- The role answers "may this user open this page?". A second check answers "may they see this record?":
  `EmployeeAccess` limits every employee query to the user's scope.
- A record outside the scope answers 404, not 403, so ids cannot be guessed.
- Hiding a button is only for convenience. The server always checks.

## Matrix

| Action | Admin | HR Manager | HR Officer | Dept. Manager | Employee | Auditor |
| --- | --- | --- | --- | --- | --- | --- |
| Manage users and roles | Yes | - | - | - | - | - |
| Add and edit employees | - | Yes | Yes | - | - | - |
| Delete and restore employees | - | Yes | - | - | - | - |
| View employees | - (accounts only) | All | All | Self and direct reports | Self | All, read-only |
| Manage departments and positions | - | Yes | - | - | - | - |
| Work hours and weekend | Yes | - | - | - | - | - |
| Public holidays, leave types and balances | - | Yes | - | - | - | - |
| Request leave | - | Yes | Yes | Yes | Yes | - |
| Approve leave | - | Yes | Yes | Direct reports | - | - |
| View attendance | - | All | All | Self and direct reports | Self | All, read-only |
| Correct attendance | - | Yes | Yes | Direct reports who work in HR | - | - |
| View reports (Phase 6) | - | Yes | Employees and attendance | Direct reports | - | Yes |
| View audit log (Phase 6) | Without the values of HR records | HR actions only | - | - | - | Yes |

## Why

- Separation of duties: the Admin runs the system but does not see or change HR data. In the audit log the Admin sees who
  changed which HR record, when, and which fields, but not the old and new values.
- "HR actions only" is the audit log without user accounts, sign-ins and refused pages. The recent HR activity on the
  dashboard is for the users of the dashboard who may see the audit log: the HR Manager and the Auditor.
- "Dept. Manager" means the employees who report directly to that person, not the whole department.
- Leave needs two approvals: the direct manager, then HR. One is enough when the manager works in HR, when the employee
  is the HR Manager, or when there is no manager who can sign in. Nobody decides on their own request.
- The requests of HR users go to their direct manager or to an HR Manager, never to a colleague or to their own team.
- Days of approved leave on which the employee was suspended do not count as leave. They go back to the balance when the
  suspension ends, also when the service ends.
- The request of a suspended employee waits until they return. When a manager is suspended or leaves, the requests of the
  team go to the new manager or to HR, who is notified.
- Nobody corrects their own attendance. An HR user's attendance is corrected by their direct manager; when no manager
  can do it, another HR user does, so a mistake can always be fixed.
- Nobody decides on their own employment: HR users cannot transfer, promote, activate, suspend or delete themselves, or
  end their own service. Another HR user does it.
- The first HR Manager is created with the Admin by `--setup`, because the Admin cannot add employees and an HR account
  needs an employee.
- Nobody renews their own contract. HR is notified 30 days before a contract ends (once for each end date), except the
  HR user whose contract it is.
