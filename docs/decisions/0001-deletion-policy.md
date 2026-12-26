# 0001: Deletion policy

Status: accepted (Phase 3)

## Decision

Every table falls into one of three groups.

### 1. Soft delete (implements `ISoftDeletable`)

The row gets `IsDeleted`, `DeletedAtUtc` and `DeletedByUserId`, disappears from normal
queries through a global query filter, and can be restored. Delete and restore are both
written to the audit log.

| Table | When delete is allowed |
| --- | --- |
| Employee | Only to fix a data-entry mistake: within 24 hours of creation (configurable) **and** the employee has no linked records (attendance, leave requests, balances), is not a department manager and is not anyone's direct manager. Otherwise end the service instead (status Terminated, with a reason such as Resignation). |
| Department | Created by mistake: no employee or position was ever linked to it. A used department is deactivated (`IsActive = false`) instead. |
| Position | Created by mistake: no employee ever held it. A used position is deactivated (`IsActive = false`) instead. |
| LeaveType | Never used by a request. A used type is deactivated (`IsActive = false`) instead. |

### 2. Never deleted (state changes instead)

| Table | What happens instead |
| --- | --- |
| LeaveRequest | The owner cancels it while it is pending: status becomes `Cancelled`. |
| LeaveApproval | Permanent record of each decision. |
| EmploymentHistory | Permanent record of transfers and promotions. |
| Suspension | Permanent record; it gets an end date when the employee returns. |
| AttendanceSession | HR corrects it: status becomes `Corrected`, old and new values go to the audit log. |
| LeaveBalance | One row per employee, type and year; only adjusted. |
| WorkSettings | A single row; only edited. |
| AuditLog | Append-only: never edited, never deleted. |
| Identity users | Disabled (locked out), never deleted. |

### 3. Hard delete

| Table | Reason |
| --- | --- |
| PublicHoliday | A wrong date has no history worth keeping. The delete itself is audited. |
| Notification | No historical value; old notifications can be purged. |

## Notes

- Employee numbers are never reused, so the unique index on `EmployeeNumber` includes deleted rows.
- Permanent removal of soft-deleted data (retention rules) is deferred.
