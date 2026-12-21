using HRMS.Domain.Common;

namespace HRMS.Domain.LeaveManagement;

/// <summary>
/// One decision on a leave request, by the manager or by HR. Permanent record; created only by <see cref="LeaveRequest"/>.
/// </summary>
public sealed class LeaveApproval : Entity
{
    public const int CommentMaxLength = 500;

    // Used by LeaveRequest and by EF Core; the parameter names match the properties.
    internal LeaveApproval(
        LeaveApprovalStage stage,
        int approverEmployeeId,
        LeaveDecision decision,
        string? comment,
        DateTime decidedAtUtc)
    {
        Stage = stage;
        ApproverEmployeeId = approverEmployeeId;
        Decision = decision;
        Comment = comment;
        DecidedAtUtc = decidedAtUtc;
    }

    public int LeaveRequestId { get; private set; }

    public LeaveApprovalStage Stage { get; private set; }

    public int ApproverEmployeeId { get; private set; }

    public LeaveDecision Decision { get; private set; }

    /// <summary>Optional when approving, required when rejecting.</summary>
    public string? Comment { get; private set; }

    public DateTime DecidedAtUtc { get; private set; }
}
