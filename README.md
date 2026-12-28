# HRMS

A Human Resource Management System for managing employees, organization structure, attendance and leave.

## Tech stack

- .NET 10 (SDK pinned in `global.json`)
- ASP.NET Core MVC
- SQL Server (LocalDB for development) with EF Core 10
- ASP.NET Core Identity for login and roles
- xUnit and ArchUnitNET for tests

## Solution structure

```
HRMS.slnx
src/
  HRMS.Domain          Core business rules, no dependencies
  HRMS.Application     Use cases; depends on Domain only
  HRMS.Infrastructure  Database and external services; depends on Application
  HRMS.Web             ASP.NET Core MVC front end
tests/
  HRMS.UnitTests
  HRMS.IntegrationTests
  HRMS.ArchitectureTests  Enforces layer and module boundaries
```

The code is split into 8 modules: Identity, Employees, Organization, Attendance,
LeaveManagement, Reporting, Audit and Integration. A module uses another module only
through that module's `Contracts` namespace.

Shared settings live in `Directory.Build.props`; NuGet versions live in `Directory.Packages.props`.

## Getting started

Requirements: the .NET 10 SDK and SQL Server LocalDB (installed with Visual Studio).

```
dotnet tool restore
dotnet ef database update --project src/HRMS.Infrastructure --startup-project src/HRMS.Web
dotnet user-secrets set "Seed:DevPassword" "<a strong password>" --project src/HRMS.Web
dotnet run --project src/HRMS.Web
```

1. `dotnet tool restore` installs the `dotnet-ef` tool version pinned in `dotnet-tools.json`.
2. `dotnet ef database update` creates the `HrmsDev` database from the migrations.
   Run it again after pulling a change that adds a migration.
3. The user secret is the password of the test accounts. It stays on your machine and is never committed.
4. On the first run in Development, the app adds sample data: roles, work settings, leave types,
   departments, positions, employees and one test account per role. Running again adds nothing.

The site runs on https://localhost:7235. Use HTTPS: the login cookie is never sent over plain HTTP.
If the browser does not trust the certificate, run `dotnet dev-certs https --trust` once.

Test accounts (all use the `Seed:DevPassword` password):

| Email | Role |
|---|---|
| admin@hrms.local | SystemAdministrator |
| hr.manager@hrms.local | HRManager |
| hr.officer@hrms.local | HROfficer |
| it.manager@hrms.local | DepartmentManager |
| employee@hrms.local | Employee |
| auditor@hrms.local | Auditor |

## First start on a server

Outside Development nothing is added automatically. After the migrations, run once in a console window on the server:

```
HRMS.Web.exe --setup
```

It asks for the Admin and the first HR Manager, then adds both accounts, the roles, the leave types and the Human Resources
department. Both users choose a new password at the first sign-in. It works only while the database has no accounts.

- `docs/deployment/database-account.sql` limits the database account of the site, so it cannot change the audit log.
- The site does not start in Production until the setting `AllowedHosts` holds its name.
- Warnings and errors go to the Windows Event Log (Application, source `HRMS`). An administrator creates the source once:
  `New-EventLog -LogName Application -SourceName HRMS`

## Database

- One `HrmsDbContext` for all modules; each entity has its own configuration class in its module's folder.
- Migrations live in `src/HRMS.Infrastructure/Persistence/Migrations`. After changing an entity:
  `dotnet ef migrations add <Name> --project src/HRMS.Infrastructure --startup-project src/HRMS.Web`
- Employees, departments, positions and leave types are soft deleted (hidden, never removed).
  See `docs/decisions/0001-deletion-policy.md`. An employee can be deleted for 24 hours after being added
  (setting `Hrms:EmployeeDeleteWindowHours`).
- One work email belongs to one current employee. Someone who left and returns gets a new record, with the same email if needed.
- Employee photos are files in `src/HRMS.Web/App_Data/photos` (setting `Hrms:PhotoFolder`), not in the database.
  They are not in Git, and only people who may see the employee can open them.
- Created/updated columns are filled automatically, and every DateTime is stored in UTC.
- Every create, update, delete and restore of a business record is written to `AuditLogs` automatically,
  in the same transaction: who, when, and the old and new value of each changed field. Private fields
  (phone, reasons and notes) show only `[hidden]`; login accounts are never captured this way.

## Sign-in

- Every page needs a signed-in user unless it is marked `[AllowAnonymous]`.
- Controllers use `IAccountService`; only Infrastructure talks to ASP.NET Core Identity.
- A failed sign-in always shows the same message. The real reason is in `AuditLogs` (`Auth.*` actions).
- An account with `MustChangePassword = 1` can open only the change-password page until it picks a new password.

## Permissions

Pages ask for a permission, never a role. The matrix and the reasons are in
`docs/decisions/0002-roles-and-permissions.md`. `EmployeeAccess` also limits which employee records a user sees.

## Error handling

- The pages are in English and Arabic. A new text is written as `T("...")` and gets its Arabic in
  `src/HRMS.Web/Localization/Texts.ar.resx`; a test fails when it is missing. See `docs/decisions/0006-languages.md`.
- Business rule errors, "changed by another user" and duplicate values appear inside the form
  (`AppController.TryRunAsync`), so the user keeps what they typed.
- Anything else shows one general error page with a reference number. The technical details are only in
  the logs, under the same number; `AuditLogs.CorrelationId` holds it too.
- This is the same in Development: look at the console window for the full exception.

## Tests

```
dotnet build HRMS.slnx
dotnet test HRMS.slnx
```

The database tests in `HRMS.IntegrationTests/Database` create a separate `HrmsTests` database on
LocalDB, run against it, and drop it. Without LocalDB they are skipped, unless the `HRMS_TEST_DB`
environment variable holds a connection string to another SQL Server.

## Status

- Phase 2 (solution skeleton): complete.
- Phase 3 (domain model, database, Identity): complete.
- Phase 4 (core HR modules): in progress. Done: audit log, error handling, sign-in and passwords, permissions, site layout, departments, positions, employee list and profile, adding and editing employees, transfers and promotions, status changes and contract renewal, deleting and restoring employees, user accounts.
