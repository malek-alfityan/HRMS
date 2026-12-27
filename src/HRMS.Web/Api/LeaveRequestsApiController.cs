using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.LeaveManagement;
using HRMS.Domain.LeaveManagement;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Api;

public enum LeaveRequestView
{
    /// <summary>The user's own requests, the latest first day first.</summary>
    Mine,

    /// <summary>The requests that wait for the user's decision, the closest first day first.</summary>
    Waiting,
}

public sealed record LeaveRequestListRequest : PagedRequest
{
    [Description("Mine: your own requests. Waiting: the requests that wait for your decision, for managers and HR.")]
    public LeaveRequestView View { get; init; }
}

/// <param name="Employee">Null in your own list.</param>
public sealed record LeaveRequestSummaryResponse(
    int Id, string? Employee, string LeaveType, DateOnly StartDate, DateOnly EndDate, int WorkingDays, LeaveRequestStatus Status)
{
    public static LeaveRequestSummaryResponse From(LeaveRequestItem request) => new(
        request.Id, null, request.LeaveType, request.StartDate, request.EndDate, request.WorkingDays, request.Status);

    public static LeaveRequestSummaryResponse From(WaitingLeave request) => new(
        request.Id,
        request.EmployeeName,
        request.LeaveType,
        request.StartDate,
        request.EndDate,
        request.WorkingDays,
        request.Status);
}

/// <param name="DecidedAt">Company time.</param>
public sealed record LeaveDecisionResponse(
    LeaveApprovalStage Stage, string Approver, LeaveDecision Decision, string? Comment, DateTime DecidedAt);

/// <param name="SubmittedAt">Company time.</param>
public sealed record LeaveRequestResponse(
    int Id,
    int LeaveTypeId,
    string LeaveType,
    DateOnly StartDate,
    DateOnly EndDate,
    int WorkingDays,
    LeaveRequestStatus Status,
    string? Reason,
    DateTime SubmittedAt,
    IReadOnlyList<LeaveDecisionResponse> Decisions)
{
    public static LeaveRequestResponse From(LeaveRequestDetails details) => new(
        details.Request.Id,
        details.LeaveTypeId,
        details.Request.LeaveType,
        details.Request.StartDate,
        details.Request.EndDate,
        details.Request.WorkingDays,
        details.Request.Status,
        details.Reason,
        details.SubmittedAt,
        [.. details.Decisions.Select(d => new LeaveDecisionResponse(d.Stage, d.Approver, d.Decision, d.Comment, d.DecidedAt))]);
}

/// <param name="AvailableDays">What can still be requested. Null when there is no balance for that year yet.</param>
/// <param name="PendingDays">Days in requests that wait for an answer.</param>
public sealed record LeaveBalanceResponse(int Year, decimal? AvailableDays, int PendingDays);

/// <param name="Balances">Empty for a type without a balance.</param>
public sealed record LeaveOptionResponse(int Id, string Name, bool UsesBalance, IReadOnlyList<LeaveBalanceResponse> Balances)
{
    public static LeaveOptionResponse From(LeaveChoice choice) => new(
        choice.LeaveTypeId,
        choice.Name,
        choice.UsesBalance,
        [.. choice.Years.Select(y => new LeaveBalanceResponse(y.Year, y.AvailableDays, y.PendingDays))]);
}

public sealed record SubmitLeaveRequest
{
    [Required(ErrorMessage = "Please choose the leave type.")]
    public int? LeaveTypeId { get; init; }

    [Required(ErrorMessage = "Please enter the first day.")]
    public DateOnly? StartDate { get; init; }

    [Required(ErrorMessage = "Please enter the last day.")]
    public DateOnly? EndDate { get; init; }

    [StringLength(LeaveRequest.ReasonMaxLength, ErrorMessage = "The reason must be {1} characters or fewer.")]
    public string? Reason { get; init; }

    public LeaveRequestInput ToInput() => new(LeaveTypeId!.Value, StartDate!.Value, EndDate!.Value, Reason);
}

/// <summary>The employee always comes from the login, so nobody can read or send a request for someone else.</summary>
[Route("api/v1/leave-requests")]
[Authorize(Policy = Permissions.RequestLeave)]
[Tags("Leave requests")]
public class LeaveRequestsApiController(IMyLeaveRequests requests, ILeaveApprovals approvals, ICurrentUser currentUser)
    : ApiControllerBase
{
    [HttpGet]
    [EndpointSummary("Your own leave requests, or those that wait for your decision")]
    [ProducesResponseType<PagedResponse<LeaveRequestSummaryResponse>>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> List([FromQuery] LeaveRequestListRequest request, CancellationToken cancellationToken)
    {
        if (request.View == LeaveRequestView.Mine)
        {
            return Ok(PagedResponse<LeaveRequestSummaryResponse>.From(
                await requests.ListAsync(request.Page, request.PageSize, cancellationToken), LeaveRequestSummaryResponse.From));
        }

        if (!currentUser.HasPermission(Permissions.ApproveLeave))
        {
            return Forbid();
        }

        // The use case gives all of them: only a few wait at a time.
        var waiting = await approvals.ListWaitingAsync(cancellationToken);
        return Ok(PagedResponse<LeaveRequestSummaryResponse>.From(
            PagedList<WaitingLeave>.FromAll(waiting, request.Page, request.PageSize), LeaveRequestSummaryResponse.From));
    }

    [HttpGet("{id:int}")]
    [EndpointSummary("One of your own leave requests, with the decisions")]
    [ProducesResponseType<LeaveRequestResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(int id, CancellationToken cancellationToken) =>
        await FindAsync(id, cancellationToken) is { } request ? Ok(request) : NotFound();

    [HttpGet("options")]
    [EndpointSummary("The leave types you can request, with your balance")]
    [ProducesResponseType<IReadOnlyList<LeaveOptionResponse>>(StatusCodes.Status200OK, "application/json")]
    public async Task<IReadOnlyList<LeaveOptionResponse>> Options(CancellationToken cancellationToken) =>
        [.. (await requests.ListChoicesAsync(cancellationToken: cancellationToken)).Select(LeaveOptionResponse.From)];

    [HttpPost]
    [EndpointSummary("Submit a leave request for yourself")]
    [EndpointDescription("Answers 404 when your account has no working employee record.")]
    [ProducesResponseType<LeaveRequestResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Submit(SubmitLeaveRequest request, CancellationToken cancellationToken) =>
        await requests.SubmitAsync(request.ToInput(), cancellationToken) is { } submitted
            ? CreatedAtAction(nameof(Get), new { id = submitted.Id }, await FindAsync(submitted.Id, cancellationToken))
            : NotFound();

    private async Task<LeaveRequestResponse?> FindAsync(int id, CancellationToken cancellationToken) =>
        await requests.FindAsync(id, cancellationToken) is { } details ? LeaveRequestResponse.From(details) : null;
}
