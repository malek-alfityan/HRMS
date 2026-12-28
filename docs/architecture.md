# Architecture

HRMS is a modular monolith: one application and one database, with the code divided into business modules.

## Layers

```mermaid
flowchart TD
    Browser([Browser]) --> Web
    Program([Program that uses the API]) --> Web
    Web["<b>HRMS.Web</b><br/>MVC controllers and Razor pages, REST API, languages, security headers"]
    App["<b>HRMS.Application</b><br/>Use cases as interfaces, their inputs and results, permissions, messages"]
    Domain["<b>HRMS.Domain</b><br/>Entities and the rules of one record"]
    Infra["<b>HRMS.Infrastructure</b><br/>Implements the use cases with EF Core, Identity and the holiday service"]
    Web --> App
    App --> Domain
    Infra --> App
    Infra --> Db[(SQL Server)]
    Infra --> Files[(Photo folder)]
    Infra --> Holidays([Calendarific])
    Web -. "only to register the services at the start" .-> Infra
```

An arrow means "depends on". The Domain depends on nothing, so its rules can be tested without a database or a web server.

| Layer | Holds | Must not |
| --- | --- | --- |
| Web | Reading a request, asking a use case, choosing the page or the status code | Use EF Core, or hold business rules |
| Application | What the system can do (`ILeaveApprovals`), who may do it (`Permissions`), the messages | Know the database or the web |
| Domain | Rules of one record, for example "a request is decided once" | Know any other project |
| Infrastructure | Queries, transactions, rules that need the database (balance, overlap, unique values), outside services | Be used by a controller directly |

`HRMS.ArchitectureTests` checks these rules on the compiled code, so a wrong reference fails the tests.

## Modules

| Module | Responsible for |
| --- | --- |
| Identity | Sign-in, passwords, user accounts, roles and permissions |
| Employees | Profiles, photos, transfers and promotions, status, contract, employment history |
| Organization | Departments and positions |
| Attendance | Check-in and check-out, corrections, work settings, public holidays and their suggestions |
| LeaveManagement | Leave types, balances, requests and approvals |
| Reporting | Dashboard, reports, CSV files, reading the audit log |
| Audit | Writing the audit log |
| Integration | Reserved for services that several modules share. It is empty: the only outside service gives holidays, so its client is part of Attendance. |

Notifications is a small ninth part that Attendance, Employees and LeaveManagement use to tell a user something.

Each module is a folder with the same name in every layer. In the Application layer a module uses another one only through its
`Contracts` folder:

```mermaid
flowchart LR
    LeaveManagement -- "is this a working day?" --> Attendance
    LeaveManagement -- "which employees may this user see?" --> Employees
    Attendance -- "which employees may this user see?" --> Employees
    Employees -- "someone transferred, was suspended or left" --> Handler{{IEmployeeChangeHandler}}
    Attendance -- "a holiday was added or deleted" --> Handler2{{IHolidayChangeHandler}}
    LeaveManagement -. implements .-> Handler
    Attendance -. implements .-> Handler
    LeaveManagement -. implements .-> Handler2
    Reporting == reads ==> All[(tables of all modules)]
```

- All modules also use the permissions and the user directory of Identity.
- **Reacting to another module.** Employees does not know that leave exists. It calls every `IEmployeeChangeHandler`, and
  LeaveManagement cancels the requests of someone who left, in the same transaction. If one part fails, nothing is saved.
- **Reporting is the exception.** It reads the tables of every module, because a report joins them. It never changes them.
- **One database context.** The Infrastructure classes share `HrmsDbContext`, and some queries join a table of another module, for
  example to show the name of a department. Between tables of different modules there are ids and foreign keys, but no
  navigation properties, so one module cannot change the records of another by accident.

## One request, from the page to the database

A manager approves a leave request:

```mermaid
sequenceDiagram
    actor M as Manager
    participant C as LeaveApprovalsController (Web)
    participant U as ILeaveApprovals (Application)
    participant I as LeaveApprovals (Infrastructure)
    participant E as LeaveRequest (Domain)
    participant D as SQL Server
    M->>C: Approve
    C->>C: signed in? permission? anti-forgery token?
    C->>U: ApproveAsync
    U->>I: implemented by
    I->>D: begin transaction, read the request
    I->>I: may this user decide on this request?
    I->>E: ApproveByManager
    E->>E: still waiting for the manager? not their own?
    I->>D: save the decision, the notification and the audit entry
    D-->>I: commit
    I-->>C: done
    C-->>M: redirect to the list with a message
```

The API uses the same use cases, so a rule cannot be avoided by calling the API instead of the page.

## Shared behaviour

| Subject | Solution |
| --- | --- |
| Validation | Form models check the shape of the input. Entities and use cases check the rules and throw `DomainException` with the name of the field. |
| Errors | One place, `ErrorController`: a page for people and Problem Details for programs. No technical details, only a reference number. |
| Transactions | One use case is one transaction. Two users at the same moment are handled with row versions and locks. |
| Audit | A save interceptor writes the entry in the same transaction as the change, so a change without an entry is not possible. |
| Time | Moments are UTC. The date of the company comes from `CompanyClock` (Asia/Amman). |
| Work in the background | Every hour the site looks for forgotten check-outs, suspensions that ended and contracts that end soon. |

## Decisions and their price

| Decision | Why | What it costs |
| --- | --- | --- |
| Modular monolith, not microservices | One team and one company. One transaction covers a change in two modules. | All modules are installed together. |
| One `HrmsDbContext` | Foreign keys and transactions across modules, one set of migrations. | The database does not enforce the module boundaries. |
| No generic repository, MediatR or AutoMapper | EF Core already is a repository. A direct call is easier to follow, and the compiler checks a mapping written by hand. | Some lines are written by hand. |
| `Employee.Create(...)` instead of `new` | All checks happen before the object exists, so there is never an employee with invalid data. The constructor is private. | Each entity has one more method. |
| Cookies, not tokens, for the API | The site and the API are one application (`decisions/0004-rest-api.md`). | A mobile app would need tokens to be added. |
| HR sees suggested holidays before they are saved | Dates of religious holidays are estimates. | HR confirms them once a year. |

More decisions: [deletion](decisions/0001-deletion-policy.md), [roles and permissions](decisions/0002-roles-and-permissions.md),
[report definitions](decisions/0003-report-definitions.md), [REST API](decisions/0004-rest-api.md),
[holiday service](decisions/0005-holiday-service.md), [languages](decisions/0006-languages.md).

## Adding a feature

1. Put the rules of one record in its entity (Domain), with unit tests.
2. Describe the use case as an interface in the module's folder in Application.
3. Implement it in the same folder in Infrastructure and register it in `DependencyInjection`.
4. Add the controller and the page, with a permission from `Permissions`. `PageSecurityTests` fails for a page without one.
5. Write every text as `T("...")` and add its Arabic. `ArabicTextTests` fails when it is missing.
6. If an entity changed, add a migration. `Migrations_MatchTheModel` fails when it is forgotten.
