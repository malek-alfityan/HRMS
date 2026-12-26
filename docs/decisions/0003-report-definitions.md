# 0003: What the numbers mean

Status: accepted (Phase 6)

## Decision

The dashboard and the reports use the same definitions, so the same question always gets the same answer.

| Number | Definition |
| --- | --- |
| Active employees | Status Active or Probation, and not deleted. Suspended and terminated employees are not counted. |
| On leave today | Active employees with approved leave today. They are still active, so they are part of that number. |
| Suspended | Status Suspended. Never part of the active employees. |
| Employees by status | Everyone who is not deleted, by their status now. Includes terminated employees. |
| Active employees by department and position | The active employees, by their department and position now. The departments add up to the number of active employees. |
| Pending leave | Requests without a final answer. "Manager" means the direct manager can decide now; all others wait for HR. |
| Days present | Working days with at least one check-in. |
| Days late | Days present on which the first check-in was late. |
| Days on leave | Working days of approved leave without a check-in. |
| Days suspended | Working days of a suspension without a check-in. A day with approved leave too counts only here. |
| Days absent | Working days that are over, without a check-in and without approved leave. See below. |
| Hours missing | The part of the work day (Work settings) that was not done, for example after a late check-in, added up over days present that are over. An absent day is not in it, because it is already counted as a day; a day without a check-out is left out. Leave and suspension never add missing hours, also when the employee checked in on that day. Extra time on one day does not make up for another. Part-time employees are left out, because their hours are not in the system. |
| Hours worked | All time between check-in and check-out, also on weekends and holidays. Records without a check-out add nothing and are counted separately. |
| Leave requests in a period | Requests submitted in the period, both days included, whatever the days of the leave are. |
| Approval rate | Approved requests out of the approved and rejected ones. Pending and cancelled requests are left out. |
| Days approved | Working days of the approved requests. |
| New hires | Hire date inside the chosen period, both days included. Counted even if the employee left later. |

The attendance summary shows the same numbers for each employee who was employed on a day of the period, and their total
is the number on the dashboard. One day shows the hours worked, a longer period the hours missing. Days are added up over all employees: 3 employees who came 2 days are 6 days present. Working days are the days
without weekends and public holidays, as set today.

A day is never counted as absence when it is:

- today, because the employee can still come;
- before the hire date, after the last working day, or not after the day the employee was added to the system;
- part of a suspension (table `Suspensions`);
- of an employee without a user account, who cannot check in.

## Whose data

- HR and the Auditor: the whole company.
- A department manager: the employees who report directly to them, without the manager.
- `ReportScope` applies this rule once, for every number and report.

## Good to know

- The leave reports do not show the reason of a request or of a rejection, because it can be personal.
- Every report can be downloaded as a CSV file, with all rows of the chosen filters and without the total row, so Excel can
  add the numbers up itself. The download has the same permission as the page and is written to the audit log.
- Text that Excel would read as a formula gets a `'` in front, so a name can never run something on the reader's computer.
- Dates are company dates (`Hrms:TimeZoneId`), not UTC.
- An employee added before their first day already has the status Active, so they count as active from the day they are added.
- The numbers are counted by SQL Server when the page opens. Nothing is stored, so they cannot be out of date.
