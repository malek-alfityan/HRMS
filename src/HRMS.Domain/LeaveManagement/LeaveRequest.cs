using HRMS.Domain.Common;

namespace HRMS.Domain.LeaveManagement;

/// <summary>
/// A leave request with a two-stage approval: direct manager, then HR (FR-06, UC-18 to UC-21).
/// Application calculates WorkingDays (without weekends and holidays) and checks balance,
/// overlaps, the department limit and that the approver is allowed; this class guards the
/// order of the steps.
/// </summary>
public sealed class LeaveRequest : AuditableEntity
{
    public const int ReasonMaxLength = 500;

    private readonly List<LeaveApproval> _approvals = [];

    // Used by EF Core when it loads a row; the parameter names match the properties.
    private LeaveRequest(
        int employeeId,
        int leaveTypeId,
        DateOnly startDate,
        DateOnly endDate,
        int workingDays,
        string? reason,
        LeaveRequestStatus status,
        DateTime submittedAtUtc)
    {
        EmployeeId = employeeId;
        LeaveTypeId = leaveTypeId;
        StartDate = startDate;
        EndDate = endDate;
        WorkingDays = workingDays;
        Reason = reason;
        Status = status;
        SubmittedAtUtc = submittedAtUtc;
    }

    public int EmployeeId { get; private set; }

    public int LeaveTypeId { get; private set; }

    public DateOnly StartDate { get; private set; }

    public DateOnly EndDate { get; private set; }

    /// <summary>Days that count as leave: the range without weekends and public holidays.</summary>
    public int WorkingDays { get; private set; }

    public string? Reason { get; private set; }

    public LeaveRequestStatus Status { get; private set; }

    public DateTime SubmittedAtUtc { get; private set; }

    public IReadOnlyCollection<LeaveApproval> Approvals => _approvals.AsReadOnly();

    /// <summary>True until the first decision, which is when the owner may still edit or cancel.</summary>
    public bool CanBeChangedByOwner =>
        _approvals.Count == 0 && Status is LeaveRequestStatus.PendingManager or LeaveRequestStatus.PendingHr;

    /// <summary>
    /// Submits a request (UC-18). Without a direct manager it goes straight to HR.
    /// </summary>
    public static LeaveRequest Submit(
        int employeeId,
        int leaveTypeId,
        DateOnly startDate,
        DateOnly endDate,
        int workingDays,
        string? reason,
        DateTime submittedAtUtc,
        bool hasDirectManager)
    {
        ValidatePeriod(startDate, endDate, workingDays);

        return new LeaveRequest(
            Guard.ValidId(employeeId, "Employee"),
            Guard.ValidId(leaveTypeId, "Leave type"),
            startDate,
            endDate,
            workingDays,
            Guard.Optional(reason, ReasonMaxLength, "Reason"),
            hasDirectManager ? LeaveRequestStatus.PendingManager : LeaveRequestStatus.PendingHr,
            Guard.Utc(submittedAtUtc, "Submitted time"));
    }

    /// <summary>The owner edits the request before anyone decided (UC-19).</summary>
    public void Update(int leaveTypeId, DateOnly startDate, DateOnly endDate, int workingDays, string? reason)
    {
        EnsureOwnerCanChange();
        ValidatePeriod(startDate, endDate, workingDays);

        LeaveTypeId = Guard.ValidId(leaveTypeId, "Leave type");
        StartDate = startDate;
        EndDate = endDate;
        WorkingDays = workingDays;
        Reason = Guard.Optional(reason, ReasonMaxLength, "Reason");
    }

    /// <summary>The owner cancels the request before anyone decided (UC-19).</summary>
    public void Cancel()
    {
        EnsureOwnerCanChange();
        Status = LeaveRequestStatus.Cancelled;
    }

    /// <summary>
    /// The system cancels what the employee cannot take any more because their service ended: a request without
    /// an answer, or approved leave after the last working day. Application returns the days to the balance.
    /// </summary>
    public void CancelBecauseServiceEnded()
    {
        if (Status is LeaveRequestStatus.Rejected or LeaveRequestStatus.Cancelled)
        {
            throw new DomainException("A rejected or cancelled request cannot be cancelled again.");
        }

        Status = LeaveRequestStatus.Cancelled;
    }

    /// <summary>Approved leave that was running on the last working day ends on that day.</summary>
    public void Shorten(DateOnly endDate, int workingDays)
    {
        if (Status != LeaveRequestStatus.Approved)
        {
            throw new DomainException("Only approved leave can be shortened.");
        }

        if (endDate >= EndDate || workingDays > WorkingDays)
        {
            throw new DomainException("Leave can only be made shorter.");
        }

        ValidatePeriod(StartDate, endDate, workingDays);
        EndDate = endDate;
        WorkingDays = workingDays;
    }

    /// <summary>
    /// Approved leave costs more or fewer days: a public holiday was added or deleted, or the employee was suspended.
    /// Zero is possible, when no day of the leave is left.
    /// </summary>
    public void CorrectWorkingDays(int workingDays)
    {
        if (Status != LeaveRequestStatus.Approved)
        {
            throw new DomainException("Only approved leave can be corrected.");
        }

        if (workingDays < 0 || workingDays > DaysInPeriod(StartDate, EndDate))
        {
            throw new DomainException("Working days cannot be more than the days in the period.");
        }

        WorkingDays = workingDays;
    }

    /// <summary>The direct manager can no longer decide, for example because they left, so HR decides alone.</summary>
    public void SendToHr()
    {
        if (Status == LeaveRequestStatus.PendingManager)
        {
            Status = LeaveRequestStatus.PendingHr;
        }
    }

    /// <summary>Counts the days again before the final approval: a public holiday may have been added after the request.</summary>
    public void RecountWorkingDays(int workingDays)
    {
        if (Status is not (LeaveRequestStatus.PendingManager or LeaveRequestStatus.PendingHr))
        {
            throw new DomainException("The days of an answered request cannot change.");
        }

        ValidatePeriod(StartDate, EndDate, workingDays);
        WorkingDays = workingDays;
    }

    /// <param name="isFinal">True when no HR approval follows, because the manager works in HR or the employee is the HR Manager.</param>
    public void ApproveByManager(int approverEmployeeId, string? comment, DateTime decidedAtUtc, bool isFinal = false)
    {
        Decide(LeaveApprovalStage.Manager, LeaveRequestStatus.PendingManager, approverEmployeeId,
            LeaveDecision.Approved, comment, decidedAtUtc);
        Status = isFinal ? LeaveRequestStatus.Approved : LeaveRequestStatus.PendingHr;
    }

    public void RejectByManager(int approverEmployeeId, string reason, DateTime decidedAtUtc)
    {
        Decide(LeaveApprovalStage.Manager, LeaveRequestStatus.PendingManager, approverEmployeeId,
            LeaveDecision.Rejected, reason, decidedAtUtc);
        Status = LeaveRequestStatus.Rejected;
    }

    /// <summary>
    /// Final approval (UC-21). Application re-checks the balance and the department limit, and deducts
    /// the balance in the same transaction.
    /// </summary>
    public void ApproveByHr(int approverEmployeeId, string? comment, DateTime decidedAtUtc)
    {
        Decide(LeaveApprovalStage.HR, LeaveRequestStatus.PendingHr, approverEmployeeId,
            LeaveDecision.Approved, comment, decidedAtUtc);
        Status = LeaveRequestStatus.Approved;
    }

    public void RejectByHr(int approverEmployeeId, string reason, DateTime decidedAtUtc)
    {
        Decide(LeaveApprovalStage.HR, LeaveRequestStatus.PendingHr, approverEmployeeId,
            LeaveDecision.Rejected, reason, decidedAtUtc);
        Status = LeaveRequestStatus.Rejected;
    }

    private void Decide(
        LeaveApprovalStage stage,
        LeaveRequestStatus expectedStatus,
        int approverEmployeeId,
        LeaveDecision decision,
        string? comment,
        DateTime decidedAtUtc)
    {
        if (Status != expectedStatus)
        {
            throw new DomainException("This request is not waiting for this decision.");
        }

        if (Guard.ValidId(approverEmployeeId, "Approver") == EmployeeId)
        {
            throw new DomainException("An employee cannot decide on their own leave request.");
        }

        var text = decision == LeaveDecision.Rejected
            ? Guard.Required(comment, LeaveApproval.CommentMaxLength, "Rejection reason")
            : Guard.Optional(comment, LeaveApproval.CommentMaxLength, "Comment");

        _approvals.Add(new LeaveApproval(stage, approverEmployeeId, decision, text, Guard.Utc(decidedAtUtc, "Decision time")));
    }

    public void EnsureOwnerCanChange()
    {
        if (!CanBeChangedByOwner)
        {
            throw new DomainException("This leave request can no longer be changed because it has already been answered or cancelled.");
        }
    }

    private static void ValidatePeriod(DateOnly startDate, DateOnly endDate, int workingDays)
    {
        if (endDate < startDate)
        {
            throw new DomainException("The end date cannot be before the start date.");
        }

        if (workingDays < 1)
        {
            throw new DomainException("The request must include at least one working day.");
        }

        if (workingDays > DaysInPeriod(startDate, endDate))
        {
            throw new DomainException("Working days cannot be more than the days in the period.");
        }
    }

    private static int DaysInPeriod(DateOnly startDate, DateOnly endDate) => endDate.DayNumber - startDate.DayNumber + 1;
}
