using HRMS.Domain.Common;
using HRMS.Domain.LeaveManagement;

namespace HRMS.UnitTests.LeaveManagement;

public class LeaveRequestTests
{
    private const int Owner = 10;
    private const int Manager = 20;
    private const int HrOfficer = 30;

    private static readonly DateOnly Start = new(2027, 1, 3);
    private static readonly DateOnly End = new(2027, 1, 5);
    private static readonly DateTime Now = new(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc);

    private static LeaveRequest NewRequest(bool hasDirectManager = true) =>
        LeaveRequest.Submit(Owner, 1, Start, End, workingDays: 3, " Family trip ", Now, hasDirectManager);

    [Fact]
    public void Submit_WithManager_WaitsForManager()
    {
        var request = NewRequest();

        Assert.Equal(LeaveRequestStatus.PendingManager, request.Status);
        Assert.Equal("Family trip", request.Reason);
        Assert.True(request.CanBeChangedByOwner);
    }

    [Fact]
    public void Submit_WithoutManager_GoesStraightToHr()
    {
        Assert.Equal(LeaveRequestStatus.PendingHr, NewRequest(hasDirectManager: false).Status);
    }

    [Fact]
    public void Submit_RejectsEndBeforeStart()
    {
        Assert.Throws<DomainException>(() => LeaveRequest.Submit(Owner, 1, End, Start, 1, null, Now, true));
    }

    [Fact]
    public void Submit_RejectsZeroWorkingDays()
    {
        Assert.Throws<DomainException>(() => LeaveRequest.Submit(Owner, 1, Start, End, 0, null, Now, true));
    }

    [Fact]
    public void Submit_RejectsMoreWorkingDaysThanCalendarDays()
    {
        Assert.Throws<DomainException>(() => LeaveRequest.Submit(Owner, 1, Start, End, 4, null, Now, true));
    }

    [Fact]
    public void ManagerThenHrApproval_EndsApprovedWithTwoDecisions()
    {
        var request = NewRequest();

        request.ApproveByManager(Manager, null, Now);
        Assert.Equal(LeaveRequestStatus.PendingHr, request.Status);

        request.ApproveByHr(HrOfficer, "Enjoy", Now);

        Assert.Equal(LeaveRequestStatus.Approved, request.Status);
        Assert.Collection(request.Approvals,
            first => Assert.Equal(LeaveApprovalStage.Manager, first.Stage),
            second => Assert.Equal(LeaveApprovalStage.HR, second.Stage));
    }

    [Fact]
    public void RejectByManager_RequiresReason()
    {
        var request = NewRequest();

        Assert.Throws<DomainException>(() => request.RejectByManager(Manager, " ", Now));
    }

    [Fact]
    public void RejectByManager_EndsRejected()
    {
        var request = NewRequest();

        request.RejectByManager(Manager, "Busy period", Now);

        Assert.Equal(LeaveRequestStatus.Rejected, request.Status);
        Assert.Equal("Busy period", Assert.Single(request.Approvals).Comment);
    }

    [Fact]
    public void ApproveByHr_RejectedWhileWaitingForManager()
    {
        var request = NewRequest();

        Assert.Throws<DomainException>(() => request.ApproveByHr(HrOfficer, null, Now));
    }

    [Fact]
    public void ApproveByManager_CannotApproveTwice()
    {
        var request = NewRequest();
        request.ApproveByManager(Manager, null, Now);

        Assert.Throws<DomainException>(() => request.ApproveByManager(Manager, null, Now));
    }

    [Fact]
    public void Owner_CannotDecideOwnRequest()
    {
        var request = NewRequest(hasDirectManager: false);

        Assert.Throws<DomainException>(() => request.ApproveByHr(Owner, null, Now));
    }

    [Fact]
    public void Cancel_AllowedBeforeAnyDecision()
    {
        var request = NewRequest();

        request.Cancel();

        Assert.Equal(LeaveRequestStatus.Cancelled, request.Status);
        Assert.False(request.CanBeChangedByOwner);
    }

    [Fact]
    public void UpdateAndCancel_RejectedAfterFirstDecision()
    {
        var request = NewRequest();
        request.ApproveByManager(Manager, null, Now);

        Assert.Throws<DomainException>(() => request.Update(1, Start, End, 3, null));
        Assert.Throws<DomainException>(request.Cancel);
    }

    [Fact]
    public void Decision_RejectsNonUtcTime()
    {
        var request = NewRequest();
        var local = new DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Local);

        Assert.Throws<ArgumentException>(() => request.ApproveByManager(Manager, null, local));
    }

    [Fact]
    public void ManagerApproval_CanBeFinal()
    {
        var request = NewRequest();

        request.ApproveByManager(Manager, null, Now, isFinal: true);

        Assert.Equal(LeaveRequestStatus.Approved, request.Status);
    }

    [Fact]
    public void SendToHr_LetsHrDecide_WhenTheManagerCannot()
    {
        var request = NewRequest();

        request.SendToHr();
        request.ApproveByHr(HrOfficer, null, Now);

        Assert.Equal(LeaveRequestStatus.Approved, request.Status);
    }

    [Fact]
    public void RecountWorkingDays_WorksOnlyWhileTheRequestWaits()
    {
        var request = NewRequest(hasDirectManager: false);

        request.RecountWorkingDays(2);
        Assert.Equal(2, request.WorkingDays);

        request.ApproveByHr(HrOfficer, null, Now);
        Assert.Throws<DomainException>(() => request.RecountWorkingDays(1));
    }

    [Fact]
    public void ServiceEnd_CancelsPendingAndApprovedRequests_Once()
    {
        var pending = NewRequest();
        var approved = NewRequest(hasDirectManager: false);
        approved.ApproveByHr(HrOfficer, null, Now);

        pending.CancelBecauseServiceEnded();
        approved.CancelBecauseServiceEnded();

        Assert.Equal((LeaveRequestStatus.Cancelled, LeaveRequestStatus.Cancelled), (pending.Status, approved.Status));
        Assert.Throws<DomainException>(approved.CancelBecauseServiceEnded);
    }

    [Fact]
    public void Shorten_WorksOnlyOnApprovedLeave_AndOnlyBackwards()
    {
        var request = NewRequest(hasDirectManager: false);
        Assert.Throws<DomainException>(() => request.Shorten(Start, 1));
        request.ApproveByHr(HrOfficer, null, Now);

        Assert.Throws<DomainException>(() => request.Shorten(End, 1));
        Assert.Throws<DomainException>(() => request.Shorten(Start.AddDays(-1), 1));
        request.Shorten(Start, 1);

        Assert.Equal((Start, Start, 1), (request.StartDate, request.EndDate, request.WorkingDays));
    }

    [Fact]
    public void CorrectWorkingDays_WorksOnlyOnApprovedLeave_AndCanReachZero()
    {
        var request = NewRequest(hasDirectManager: false);
        Assert.Throws<DomainException>(() => request.CorrectWorkingDays(1));
        request.ApproveByHr(HrOfficer, null, Now);

        request.CorrectWorkingDays(0);

        Assert.Equal((LeaveRequestStatus.Approved, 0), (request.Status, request.WorkingDays));
        Assert.Throws<DomainException>(() => request.CorrectWorkingDays(-1));
        Assert.Throws<DomainException>(() => request.CorrectWorkingDays(100));
    }
}
