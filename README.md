# HRMS

A Human Resource Management System for managing employees, organization structure, attendance and leave.

## Tech stack

- .NET 10 (SDK pinned in `global.json`)
- ASP.NET Core MVC
- SQL Server with EF Core (added in a later phase)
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

## Build, test, run

```
dotnet build HRMS.slnx
dotnet test HRMS.slnx
dotnet run --project src/HRMS.Web
```

## Status

Phase 2 (solution skeleton) complete.
