using System.ComponentModel.DataAnnotations;

using HRMS.Application.Common;
using HRMS.Application.LeaveManagement;
using HRMS.Domain.LeaveManagement;

namespace HRMS.Web.Models;

/// <summary>The request form, on the home page and on the edit page. RowVersion is used only when editing.</summary>
public sealed class LeaveRequestFormViewModel
{
    [Display(Name = "Leave type")]
    [Required(ErrorMessage = "Please choose the leave type.")]
    public int? LeaveTypeId { get; set; }

    [Display(Name = "First day")]
    [Required(ErrorMessage = "Please enter the first day.")]
    public DateOnly? StartDate { get; set; }

    [Display(Name = "Last day")]
    [Required(ErrorMessage = "Please enter the last day.")]
    public DateOnly? EndDate { get; set; }

    [Display(Name = "Reason")]
    [StringLength(LeaveRequest.ReasonMaxLength, ErrorMessage = "The reason must be {1} characters or fewer.")]
    public string? Reason { get; set; }

    public byte[] RowVersion { get; set; } = [];

    public LeaveRequestInput ToInput() => new(LeaveTypeId!.Value, StartDate!.Value, EndDate!.Value, Reason);

    public static LeaveRequestFormViewModel From(LeaveRequestDetails details) => new()
    {
        LeaveTypeId = details.LeaveTypeId,
        StartDate = details.Request.StartDate,
        EndDate = details.Request.EndDate,
        Reason = details.Reason,
        RowVersion = details.RowVersion,
    };
}

/// <summary>The leave part of the home page.</summary>
public sealed record HomeLeaveViewModel(
    LeaveRequestFormViewModel Form, IReadOnlyList<LeaveChoice> Choices, IReadOnlyList<LeaveRequestItem> Latest);

public sealed record LeaveApprovalListViewModel(IReadOnlyList<WaitingLeave> Waiting, PagedList<DecidedLeave> Decided);

/// <summary>Approve or reject. The comment is required only to reject.</summary>
public sealed class LeaveDecisionFormViewModel
{
    [Display(Name = "Comment")]
    [StringLength(LeaveApproval.CommentMaxLength, ErrorMessage = "The comment must be {1} characters or fewer.")]
    public string? Comment { get; set; }

    public byte[] RowVersion { get; set; } = [];
}
