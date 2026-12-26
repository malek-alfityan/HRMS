using System.Net.Mail;

using HRMS.Domain.Common;

namespace HRMS.Domain.Employees;

/// <summary>
/// An employee file (FR-02). Department, position and manager are kept as ids, because
/// Organization is another module; Application checks that they exist and are active.
/// </summary>
public sealed class Employee : AuditableEntity, ISoftDeletable
{
    public const int EmployeeNumberMaxLength = 20;
    public const int NameMaxLength = 100;
    public const int WorkEmailMaxLength = 256;
    public const int PhoneMaxLength = 20;
    public const int WorkLocationMaxLength = 100;
    public const int PhotoPathMaxLength = 260;
    public const int IdentityUserIdMaxLength = 450;
    public const int ReasonMaxLength = 500;

    private readonly List<EmploymentHistory> _history = [];
    private readonly List<Suspension> _suspensions = [];

    // Used by EF Core when it loads a row; the parameter names match the properties.
    private Employee(
        string employeeNumber,
        string firstNameEn,
        string lastNameEn,
        string workEmail,
        DateOnly hireDate,
        EmploymentStatus employmentStatus,
        EmploymentType employmentType,
        int departmentId,
        int positionId)
    {
        EmployeeNumber = employeeNumber;
        FirstNameEn = firstNameEn;
        LastNameEn = lastNameEn;
        WorkEmail = workEmail;
        HireDate = hireDate;
        EmploymentStatus = employmentStatus;
        EmploymentType = employmentType;
        DepartmentId = departmentId;
        PositionId = positionId;
    }

    /// <summary>Unique and never reused, even after the employee is deleted.</summary>
    public string EmployeeNumber { get; private set; }

    public string FirstNameEn { get; private set; }

    public string LastNameEn { get; private set; }

    public string? FirstNameAr { get; private set; }

    public string? LastNameAr { get; private set; }

    public string WorkEmail { get; private set; }

    public string? Phone { get; private set; }

    public DateOnly HireDate { get; private set; }

    /// <summary>
    /// Last day of the current contract. Null when the contract has no end date.
    /// A renewal moves this date forward; the hire date never changes.
    /// </summary>
    public DateOnly? ContractEndDate { get; private set; }

    /// <summary>Last working day, set when the employee's service ends.</summary>
    public DateOnly? EndDate { get; private set; }

    public EmploymentStatus EmploymentStatus { get; private set; }

    public EmploymentType EmploymentType { get; private set; }

    /// <summary>Why the employee is suspended. Set only while the status is Suspended.</summary>
    public string? SuspensionReason { get; private set; }

    /// <summary>Why the service ended. Set only when the status is Terminated.</summary>
    public TerminationReason? TerminationReason { get; private set; }

    public string? TerminationNote { get; private set; }

    public int DepartmentId { get; private set; }

    public int PositionId { get; private set; }

    /// <summary>Direct manager. Application checks that the manager works in the same department.</summary>
    public int? ManagerEmployeeId { get; private set; }

    public string? WorkLocation { get; private set; }

    /// <summary>Name of the photo file in the private photo folder; the image itself is not stored in the database.</summary>
    public string? PhotoPath { get; private set; }

    /// <summary>The login account of this employee, if they use the system (at most one).</summary>
    public string? IdentityUserId { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTime? DeletedAtUtc { get; private set; }

    public string? DeletedByUserId { get; private set; }

    public IReadOnlyCollection<EmploymentHistory> History => _history.AsReadOnly();

    /// <summary>Load them before the status of a suspended employee changes.</summary>
    public IReadOnlyCollection<Suspension> Suspensions => _suspensions.AsReadOnly();

    public static Employee Create(
        string employeeNumber,
        string firstNameEn,
        string lastNameEn,
        string workEmail,
        DateOnly hireDate,
        EmploymentStatus employmentStatus,
        EmploymentType employmentType,
        int departmentId,
        int positionId,
        int? managerEmployeeId = null,
        DateOnly? contractEndDate = null)
    {
        if (employmentStatus is not (EmploymentStatus.Active or EmploymentStatus.Probation))
        {
            throw new DomainException("A new employee must start as Active or Probation.");
        }

        var employee = new Employee(
            Guard.Required(employeeNumber, EmployeeNumberMaxLength, "Employee number").ToUpperInvariant(),
            Guard.Required(firstNameEn, NameMaxLength, "English first name"),
            Guard.Required(lastNameEn, NameMaxLength, "English last name"),
            ValidWorkEmail(workEmail),
            hireDate,
            employmentStatus,
            ValidEnum(employmentType, "Employment type"),
            Guard.ValidId(departmentId, "Department"),
            Guard.ValidId(positionId, "Position"))
        {
            ManagerEmployeeId = ValidManagerId(managerEmployeeId, employeeId: 0),
            ContractEndDate = contractEndDate is null || contractEndDate > hireDate
                ? contractEndDate
                : throw new DomainException("The contract end date must be after the hire date."),
        };

        employee._history.Add(new EmploymentHistory(
            employee.DepartmentId,
            employee.PositionId,
            employee.ManagerEmployeeId,
            hireDate,
            EmploymentChangeReason.Hire));

        return employee;
    }

    /// <summary>Edits personal and contact data. Department, position and manager change only through ChangeAssignment.</summary>
    public void UpdateDetails(
        string firstNameEn,
        string lastNameEn,
        string? firstNameAr,
        string? lastNameAr,
        string workEmail,
        string? phone,
        EmploymentType employmentType,
        string? workLocation)
    {
        EnsureNotTerminated();
        FirstNameEn = Guard.Required(firstNameEn, NameMaxLength, "English first name");
        LastNameEn = Guard.Required(lastNameEn, NameMaxLength, "English last name");
        FirstNameAr = Guard.Optional(firstNameAr, NameMaxLength, "Arabic first name");
        LastNameAr = Guard.Optional(lastNameAr, NameMaxLength, "Arabic last name");
        WorkEmail = ValidWorkEmail(workEmail);
        Phone = Guard.Optional(phone, PhoneMaxLength, "Phone");
        EmploymentType = ValidEnum(employmentType, "Employment type");
        WorkLocation = Guard.Optional(workLocation, WorkLocationMaxLength, "Work location");
    }

    /// <summary>
    /// Transfer, promotion or change of manager (UC-10): closes the current history row the day before
    /// <paramref name="effectiveDate"/> and opens a new one.
    /// </summary>
    public void ChangeAssignment(
        int departmentId,
        int positionId,
        int? managerEmployeeId,
        DateOnly effectiveDate,
        EmploymentChangeReason reason)
    {
        EnsureNotTerminated();

        if (reason == EmploymentChangeReason.Hire)
        {
            throw new DomainException("Please choose a transfer, a promotion or a manager change.");
        }

        ValidEnum(reason, "Change reason");
        Guard.ValidId(departmentId, "Department");
        Guard.ValidId(positionId, "Position");
        ValidManagerId(managerEmployeeId, Id);

        EnsureReasonFits(reason, departmentId, positionId);

        if (departmentId == DepartmentId && positionId == PositionId && managerEmployeeId == ManagerEmployeeId)
        {
            throw new DomainException("This is already the direct manager. Please choose another one.", nameof(managerEmployeeId));
        }

        var current = _history.Single(h => h.IsCurrent);

        if (effectiveDate <= current.StartDate)
        {
            throw new DomainException("The change date must be after the start of the current assignment.", nameof(effectiveDate));
        }

        current.Close(effectiveDate.AddDays(-1));
        _history.Add(new EmploymentHistory(departmentId, positionId, managerEmployeeId, effectiveDate, reason));

        DepartmentId = departmentId;
        PositionId = positionId;
        ManagerEmployeeId = managerEmployeeId;
    }

    /// <summary>Ends probation, or brings a suspended employee back.</summary>
    public void Activate(DateOnly today)
    {
        EnsureNotTerminated();

        if (EmploymentStatus == EmploymentStatus.Active)
        {
            throw new DomainException("This employee is already active.");
        }

        EndSuspension(today);
        EmploymentStatus = EmploymentStatus.Active;
    }

    /// <summary>
    /// The planned time is over: the employee goes on as before, so a probation continues. The return counts from the day
    /// after the planned last day, also when the system notices it later.
    /// </summary>
    public void ReturnFromSuspension()
    {
        if (EmploymentStatus != EmploymentStatus.Suspended
            || _suspensions.Single(s => s.IsCurrent) is not { PlannedLastDay: { } lastDay } suspension)
        {
            throw new DomainException("Only a suspension with a planned last day ends by itself.");
        }

        EndSuspension(lastDay.AddDays(1));
        EmploymentStatus = suspension.StatusBefore;
    }

    /// <param name="lastDay">The employee returns on the next day. Null when it is not known yet.</param>
    public void Suspend(string reason, DateOnly today, DateOnly? lastDay = null)
    {
        EnsureNotTerminated();

        if (EmploymentStatus == EmploymentStatus.Suspended)
        {
            throw new DomainException("This employee is already suspended.");
        }

        if (lastDay < today)
        {
            throw new DomainException("The last day of the suspension cannot be before today.", nameof(lastDay));
        }

        SuspensionReason = Guard.Required(reason, ReasonMaxLength, "Suspension reason");
        _suspensions.Add(new Suspension(today, lastDay, EmploymentStatus));
        EmploymentStatus = EmploymentStatus.Suspended;
    }

    /// <summary>
    /// Ends the service (resignation, dismissal, ...). A note with the reason is required, except for retirement.
    /// The employee stays in the table with status Terminated; this is not a delete.
    /// </summary>
    public void Terminate(DateOnly lastWorkingDay, TerminationReason reason, string? note = null)
    {
        EnsureNotTerminated();

        if (lastWorkingDay < HireDate)
        {
            throw new DomainException("The last working day cannot be before the hire date.", nameof(lastWorkingDay));
        }

        var current = _history.Single(h => h.IsCurrent);

        if (lastWorkingDay < current.StartDate)
        {
            throw new DomainException("The last working day cannot be before the start of the current assignment.", nameof(lastWorkingDay));
        }

        TerminationReason = ValidEnum(reason, "Termination reason");
        // The reason must be written down, except for a normal retirement.
        TerminationNote = reason == Employees.TerminationReason.Retirement
            ? Guard.Optional(note, ReasonMaxLength, "Termination note")
            : Guard.Required(note, ReasonMaxLength, "Termination note");
        EndSuspension(lastWorkingDay.AddDays(1));
        EmploymentStatus = EmploymentStatus.Terminated;
        EndDate = lastWorkingDay;
        current.Close(lastWorkingDay);
    }

    private void EndSuspension(DateOnly firstDayAfter)
    {
        if (EmploymentStatus == EmploymentStatus.Suspended)
        {
            _suspensions.Single(s => s.IsCurrent).End(firstDayAfter);
            SuspensionReason = null;
        }
    }

    /// <summary>Gives an employee who had no contract end date a first one, for example when they move to a fixed contract.</summary>
    public void SetFirstContractEndDate(DateOnly contractEndDate)
    {
        EnsureNotTerminated();

        if (ContractEndDate is not null)
        {
            throw new DomainException("This employee already has a contract end date. Please renew the contract instead.");
        }

        ContractEndDate = contractEndDate > HireDate
            ? contractEndDate
            : throw new DomainException("The contract end date must be after the hire date.");
    }

    /// <summary>
    /// Renews the contract by moving its end date forward (usually one year). The person in charge
    /// of renewals approves it; the old and new dates go to the audit log. Not renewing a contract
    /// means Terminate with reason ContractEnded.
    /// </summary>
    public void RenewContract(DateOnly newContractEndDate)
    {
        EnsureNotTerminated();

        if (ContractEndDate is null)
        {
            throw new DomainException("This employee has no contract end date to renew.");
        }

        if (newContractEndDate <= ContractEndDate)
        {
            throw new DomainException("The new contract end date must be after the current one.", nameof(newContractEndDate));
        }

        ContractEndDate = newContractEndDate;
    }

    public void LinkUserAccount(string identityUserId)
    {
        if (IdentityUserId is not null)
        {
            throw new DomainException("This employee already has a user account.");
        }

        IdentityUserId = Guard.Required(identityUserId, IdentityUserIdMaxLength, "User account");
    }

    public void UnlinkUserAccount() => IdentityUserId = null;

    public void SetPhoto(string? photoPath) =>
        PhotoPath = Guard.Optional(photoPath, PhotoPathMaxLength, "Photo path");

    /// <summary>
    /// Brings back a record that was deleted by mistake. It is not for a former employee who returns:
    /// that person gets a new record, because each period of service has its own dates.
    /// </summary>
    public void Restore()
    {
        if (!IsDeleted)
        {
            throw new DomainException("This employee record is not deleted.");
        }

        IsDeleted = false;
        DeletedAtUtc = null;
        DeletedByUserId = null;
    }

    // The history must say what really happened.
    private void EnsureReasonFits(EmploymentChangeReason reason, int departmentId, int positionId)
    {
        var problem = reason switch
        {
            EmploymentChangeReason.Transfer when departmentId == DepartmentId =>
                "A transfer needs a different department.",
            EmploymentChangeReason.Promotion when positionId == PositionId =>
                "A promotion needs a different position.",
            EmploymentChangeReason.ManagerChange when departmentId != DepartmentId || positionId != PositionId =>
                "A manager change keeps the department and the position. Please choose a transfer or a promotion instead.",
            _ => null,
        };

        if (problem is not null)
        {
            throw new DomainException(problem, nameof(reason));
        }
    }

    private void EnsureNotTerminated()
    {
        if (EmploymentStatus == EmploymentStatus.Terminated)
        {
            throw new DomainException("An employee whose service has ended cannot be changed.");
        }
    }

    private static int? ValidManagerId(int? managerEmployeeId, int employeeId)
    {
        if (managerEmployeeId is null)
        {
            return null;
        }

        Guard.ValidId(managerEmployeeId.Value, "Manager");

        return employeeId != 0 && managerEmployeeId == employeeId
            ? throw new DomainException("An employee cannot be their own manager.")
            : managerEmployeeId;
    }

    private static string ValidWorkEmail(string workEmail)
    {
        var email = Guard.Required(workEmail, WorkEmailMaxLength, "Work email").ToLowerInvariant();

        return MailAddress.TryCreate(email, out var parsed) && parsed.Address == email
            ? email
            : throw new DomainException("Work email is not a valid email address.");
    }

    private static TEnum ValidEnum<TEnum>(TEnum value, string fieldName)
        where TEnum : struct, Enum =>
        Enum.IsDefined(value) ? value : throw new DomainException($"{fieldName} is not valid.");
}
