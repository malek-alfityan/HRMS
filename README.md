# HRMS

A Human Resource Management System for managing employees, organization structure, attendance and leave.

- Employee records with photo, transfers, promotions, suspension, contracts and employment history
- Departments and positions
- Check-in and check-out, corrections, work hours and public holidays
- Leave requests with two approvals, leave types and yearly balances
- Dashboard, reports with CSV files, and an audit log that the site can only add to
- Six roles, each with its own permissions, checked on the server for every record
- English and Arabic, on computers and phones
- A REST API with the same rules as the site

## Documentation

| Document | For |
| --- | --- |
| [User guide](docs/user-guide.md) (Arabic) | The people who use the site, for each role |
| [Architecture](docs/architecture.md) | Layers, modules, the main decisions and how to add a feature |
| [Database design](docs/database-design.md) | ER diagram, constraints and data rules |
| [REST API](docs/api-specification.md) | Addresses, permissions, examples and errors |
| [Security](docs/security.md) | What protects the system and which test proves it |
| [Deployment](docs/deployment.md) | Installing, updating, backups |
| [Acceptance checklist](docs/acceptance.md) | Every requirement, where it is, its test, and what was not built |
| [Decisions](docs/decisions) | Why things are the way they are |

## Tech stack

- .NET 10 (SDK pinned in `global.json`)
- ASP.NET Core MVC with Razor, Bootstrap 5.3.3, and a REST API with OpenAPI
- SQL Server (LocalDB for development) with EF Core 10.0.16
- ASP.NET Core Identity for login and roles
- xUnit 2.9.3 and ArchUnitNET 0.13.5 for tests

## Solution structure

```
HRMS.slnx
src/
  HRMS.Domain          Core business rules, no dependencies
  HRMS.Application     Use cases; depends on Domain only
  HRMS.Infrastructure  Database and external services; depends on Application
  HRMS.Web             Pages and REST API
tests/
  HRMS.UnitTests
  HRMS.IntegrationTests
  HRMS.ArchitectureTests  Enforces layer and module boundaries
  deployment              Installs the site on a new Windows machine and checks it (runs on GitHub)
deploy/                   Scripts for the server: install, update, backup, restore
docs/
```

The code is split into 8 modules: Identity, Employees, Organization, Attendance,
LeaveManagement, Reporting, Audit and Integration. A module uses another module only
through that module's `Contracts` namespace. Diagrams are in `docs/architecture.md`.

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
3. The user secret is the password of the test accounts: 8 characters or more, with capital and small letters, a digit and a symbol.
   It stays on your machine and is never committed.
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

Before the employees can request annual leave, sign in as the HR Manager and generate the balances of the year (Leave balances).

Optional: suggestions of public holidays need a free key of Calendarific, see `docs/decisions/0005-holiday-service.md`.
The API can be tried at `/swagger`.

## On a server

`docs/deployment.md` explains step by step how to install the site on Windows (IIS and SQL Server Express), update it, and make
and restore backups. The scripts are in `deploy`, and GitHub tests them on a new Windows machine.

- Outside Development nothing is added automatically: `HRMS.Web.exe --setup` asks for the Admin and the first HR Manager.
  It works only while the database has no accounts.
- `deploy/database-account.sql` limits the database account of the site, so it cannot change the audit log.
- The site does not start in Production until the setting `AllowedHosts` holds its name.
- Warnings and errors go to the Windows Event Log (Application, source `HRMS`).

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

Version 1.0 is complete (December 2026): all mandatory requirements are built and tested. The optional parts that were left out are
listed in [the acceptance checklist](docs/acceptance.md#not-built).
