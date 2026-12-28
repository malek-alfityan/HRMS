# Database design

SQL Server, created and changed only by EF Core migrations (`src/HRMS.Infrastructure/Persistence/Migrations`).

## ER diagram

PK is a primary key, FK a foreign key and UK a unique value. Columns that many tables share are left out (see below).
To keep the lines readable, the foreign keys of `EmploymentHistory` to the department, position and manager have no line.

```mermaid
erDiagram
    Departments ||--o{ Employees : "has"
    Positions ||--o{ Employees : "is held by"
    Departments |o--o{ Positions : "may own"
    Employees |o--o{ Departments : "manages"
    Employees |o--o{ Employees : "is direct manager of"
    AspNetUsers |o--o| Employees : "signs in as"
    Employees ||--|{ EmploymentHistory : "has"
    Employees ||--o{ Suspensions : "has"
    Employees ||--o{ AttendanceSessions : "checks in"
    Employees ||--o{ LeaveRequests : "submits"
    Employees ||--o{ LeaveBalances : "has"
    Employees ||--o{ LeaveApprovals : "decides"
    LeaveTypes ||--o{ LeaveRequests : "is used by"
    LeaveTypes ||--o{ LeaveBalances : "is counted in"
    LeaveRequests ||--o{ LeaveApprovals : "gets"
    AspNetUsers ||--o{ Notifications : "receives"
    AspNetUsers ||--o{ AspNetUserRoles : "has"
    AspNetRoles ||--o{ AspNetUserRoles : "is given by"

    Employees {
        int Id PK
        string EmployeeNumber UK
        string FirstNameEn
        string LastNameEn
        string FirstNameAr "optional"
        string LastNameAr "optional"
        string WorkEmail UK "among current employees"
        string Phone "optional"
        string WorkLocation "optional"
        date HireDate
        date ContractEndDate "optional"
        date EndDate "last working day"
        string EmploymentStatus
        string EmploymentType
        string SuspensionReason "optional"
        string TerminationReason "optional"
        string TerminationNote "optional"
        string PhotoPath "optional"
        int DepartmentId FK
        int PositionId FK
        int ManagerEmployeeId FK "optional"
        string IdentityUserId FK "optional, unique"
    }
    Departments {
        int Id PK
        string Code UK
        string NameEn
        string NameAr "optional"
        string Description "optional"
        int ManagerEmployeeId FK "optional"
        int MaxLeavePercent
        bool IsActive
    }
    Positions {
        int Id PK
        string Code UK
        string TitleEn
        string TitleAr "optional"
        string Description "optional"
        string Grade "optional"
        int DepartmentId FK "empty for the whole company"
        bool IsActive
    }
    EmploymentHistory {
        int Id PK
        int EmployeeId FK
        int DepartmentId FK
        int PositionId FK
        int ManagerEmployeeId FK "optional"
        date StartDate
        date EndDate "empty for the current row"
        string ChangeReason
    }
    Suspensions {
        int Id PK
        int EmployeeId FK
        date StartDate
        date PlannedLastDay "optional"
        date EndedOn "empty while suspended"
        string StatusBefore
    }
    AttendanceSessions {
        int Id PK
        int EmployeeId FK
        date WorkDate
        datetime CheckInUtc
        datetime CheckOutUtc "optional"
        string Status
        string Source
        bool IsLate
        bool IsOutsideWorkHours
        string CorrectionReason "optional"
    }
    LeaveTypes {
        int Id PK
        string NameEn UK
        string NameAr "optional"
        bool IsPaid
        bool UsesBalance
        int DefaultDaysPerYear
        int DaysAfterLongService "optional"
        bool IsProrated
        bool CarriesOver
        bool CountsTowardDepartmentLimit
        int MaxPastDays
        bool IsActive
    }
    LeaveBalances {
        int Id PK
        int EmployeeId FK
        int LeaveTypeId FK
        int Year
        decimal EntitledDays
        decimal CarriedOverDays
        decimal UsedDays
        bool IsLimitedByProbation
    }
    LeaveRequests {
        int Id PK
        int EmployeeId FK
        int LeaveTypeId FK
        date StartDate
        date EndDate
        int WorkingDays
        string Status
        string Reason "optional"
        datetime SubmittedAtUtc
    }
    LeaveApprovals {
        int Id PK
        int LeaveRequestId FK
        int ApproverEmployeeId FK
        string Stage "manager or HR"
        string Decision
        string Comment "optional"
        datetime DecidedAtUtc
    }
    Notifications {
        int Id PK
        string RecipientUserId FK
        string Type
        string MessageKey
        string RelatedEntity "optional"
        int RelatedId "optional"
        bool IsRead
    }
    AspNetUsers {
        string Id PK
        string Email
        string PasswordHash
        bool MustChangePassword
        datetime LockoutEnd "optional"
    }
    AspNetRoles {
        string Id PK
        string Name UK
    }
    AspNetUserRoles {
        string UserId PK, FK
        string RoleId PK, FK
    }
```

Three tables have no foreign keys:

```mermaid
erDiagram
    AuditLogs {
        int Id PK
        string ActorUserId "optional"
        string Action
        string EntityName
        string EntityId "optional"
        string ChangesJson "old and new values"
        string Outcome
        string Source
        string CorrelationId
        datetime OccurredAtUtc
    }
    PublicHolidays {
        int Id PK
        date Date UK
        string NameEn
        string NameAr "optional"
        string Source
    }
    WorkSettings {
        int Id PK
        time WorkStart
        time WorkEnd
        int LateGraceMinutes
        int EarlyArrivalMinutes
        int WeekendDays
    }
```

`AuditLogs` only writes down the ids, so an entry stays correct whatever happens to the record or the user. Identity has four
more tables (claims, logins and tokens), which the system does not use.

## Columns that many tables share

| Columns | Tables | Meaning |
| --- | --- | --- |
| `CreatedAtUtc`, `CreatedByUserId`, `UpdatedAtUtc`, `UpdatedByUserId` | Business records that can change | Filled automatically with every save |
| `IsDeleted`, `DeletedAtUtc`, `DeletedByUserId` | Employees, Departments, Positions, LeaveTypes | Soft delete, see [0001](decisions/0001-deletion-policy.md) |
| `RowVersion` | Employees, AttendanceSessions, LeaveRequests, LeaveBalances, LeaveTypes, WorkSettings | The second of two users who edit the same record gets a message instead of overwriting the first |

## Rules the database enforces

The application checks these first and shows a clear message. The database is the last guard, also when two requests come at the
same moment.

| Rule | How |
| --- | --- |
| An employee number is used once, also after a delete | Unique index on `EmployeeNumber`; the numbers come from the sequence `EmployeeNumbers` |
| One work email for one current employee | Unique index without deleted and terminated employees, so someone who returns can have it again |
| One user account for one employee | Unique index on `IdentityUserId` |
| Codes of departments and positions, and names of leave types, are unique | Unique index without deleted rows |
| One open attendance session for an employee | Unique index where `Status` is `Open` |
| One current suspension for an employee | Unique index where `EndedOn` is empty |
| One balance for an employee, type and year | Unique index |
| One decision for each stage of a request | Unique index on the request and the stage |
| An end is not before its start | Check constraints on employees, history, suspensions, attendance, leave and work hours |
| Used days are never more than the balance | Check constraint `CK_LeaveBalances_NotOverused` |
| A record that is used cannot disappear | Every business foreign key is `Restrict`; there are no cascading deletes |

Indexes on foreign keys, on employee with date (attendance, leave, history) and on the time of the audit log serve the lists and
reports.

## Decisions asked for in the requirements (6.4)

| Question | Answer |
| --- | --- |
| One manager for a department, or several? | One at most. |
| Do positions belong to a department? | They may. A position without a department is for the whole company. |
| Is there a history of transfers? | Yes, `EmploymentHistory`: one row for each department, position and manager, with dates. |
| Several positions at the same time? | No. |
| How do leave balances work? | A yearly allowance for each type, with a share for the first year and optional carry-over for one year. HR creates them each year. |
| Shifts that cross midnight? | No. A session belongs to one day; a forgotten check-out is marked and corrected by HR. |
| Is an employee number used again after a delete? | Never. |

## Dates and times

- A moment, such as a check-in, is stored in UTC (`...Utc`).
- A day, such as a hire date or a day of leave, is stored as a `date` without a time. "Today" is the date in the time zone of the
  company (`Hrms:TimeZoneId`).

## First data

The migrations add the work settings, and `BaseData` adds the six roles and the leave types. In Development the site also adds made-up employees and one
test account for each role. On a server `--setup` asks for the first accounts. No real personal data or password is in the code.
