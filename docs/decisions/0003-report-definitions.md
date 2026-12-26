# 0003: What the numbers mean

Status: accepted (Phase 6)

## Decision

The dashboard and the reports use the same definitions, so the same question always gets the same answer.

| Number | Definition |
| --- | --- |
| Active employees | Status Active or Probation, and not deleted. Suspended and terminated employees are not counted. |
| Employees by status | Everyone who is not deleted, by their status now. Includes terminated employees. |
| Active employees by department | The active employees, by their department now. The departments add up to the number of active employees. |
| New hires | Hire date inside the chosen period, both days included. Counted even if the employee left later. |

## Whose data

- HR and the Auditor: the whole company.
- A department manager: the employees who report directly to them, without the manager.
- `ReportScope` applies this rule once, for every number and report.

## Good to know

- Dates are company dates (`Hrms:TimeZoneId`), not UTC.
- An employee added before their first day already has the status Active, so they count as active from the day they are added.
- The numbers are counted by SQL Server when the page opens. Nothing is stored, so they cannot be out of date.
