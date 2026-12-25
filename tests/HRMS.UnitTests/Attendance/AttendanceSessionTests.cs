using HRMS.Domain.Attendance;
using HRMS.Domain.Common;

namespace HRMS.UnitTests.Attendance;

public class AttendanceSessionTests
{
    private static readonly DateOnly Day = new(2026, 12, 21);
    private static readonly DateTime In = new(2026, 12, 21, 5, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void CheckIn_StartsOpenFromEmployee()
    {
        var session = AttendanceSession.CheckIn(1, Day, In, isLate: true, isOutsideWorkHours: false);

        Assert.Equal(AttendanceStatus.Open, session.Status);
        Assert.Equal(AttendanceSource.Employee, session.Source);
        Assert.True(session.IsLate);
        Assert.Null(session.CheckOutUtc);
        Assert.Equal(TimeSpan.Zero, session.Duration);
    }

    [Fact]
    public void CheckIn_RejectsNonUtcTime()
    {
        var local = new DateTime(2026, 12, 21, 8, 0, 0, DateTimeKind.Local);

        Assert.Throws<ArgumentException>(() => AttendanceSession.CheckIn(1, Day, local, false, false));
    }

    [Fact]
    public void CheckOut_CompletesSession()
    {
        var session = AttendanceSession.CheckIn(1, Day, In, false, false);

        session.CheckOut(In.AddHours(9));

        Assert.Equal(AttendanceStatus.Complete, session.Status);
        Assert.Equal(TimeSpan.FromHours(9), session.Duration);
    }

    [Fact]
    public void Duration_MatchesTheTimesOnTheScreen()
    {
        // 08:00:50 to 12:30:10 is shown as 08:00 to 12:30.
        var session = AttendanceSession.CheckIn(1, Day, In.AddSeconds(50), false, false);

        session.CheckOut(In.AddHours(4).AddMinutes(30).AddSeconds(10));

        Assert.Equal(new TimeSpan(4, 30, 0), session.Duration);
    }

    [Fact]
    public void CheckOut_RejectsTimeNotAfterCheckIn()
    {
        var session = AttendanceSession.CheckIn(1, Day, In, false, false);

        Assert.Throws<DomainException>(() => session.CheckOut(In));
    }

    [Fact]
    public void CheckOut_RejectsSecondCheckOut()
    {
        var session = AttendanceSession.CheckIn(1, Day, In, false, false);
        session.CheckOut(In.AddHours(1));

        Assert.Throws<DomainException>(() => session.CheckOut(In.AddHours(2)));
    }

    [Fact]
    public void MarkMissingCheckOut_OnlyForOpenSession()
    {
        var session = AttendanceSession.CheckIn(1, Day, In, false, false);

        session.MarkMissingCheckOut();

        Assert.Equal(AttendanceStatus.MissingCheckOut, session.Status);
        Assert.Throws<DomainException>(session.MarkMissingCheckOut);
    }

    [Fact]
    public void Correct_SetsTimesReasonAndStatus()
    {
        var session = AttendanceSession.CheckIn(1, Day, In, false, false);
        session.MarkMissingCheckOut();

        session.Correct(In, In.AddHours(8), " Forgot to check out ");

        Assert.Equal(AttendanceStatus.Corrected, session.Status);
        Assert.Equal("Forgot to check out", session.CorrectionReason);
        Assert.Equal(TimeSpan.FromHours(8), session.Duration);
    }

    [Fact]
    public void Correct_RequiresReason()
    {
        var session = AttendanceSession.CheckIn(1, Day, In, false, false);

        Assert.Throws<DomainException>(() => session.Correct(In, In.AddHours(8), " "));
    }

    [Fact]
    public void AddByHr_CreatesCorrectedSessionFromHr()
    {
        var session = AttendanceSession.AddByHr(1, Day, In, In.AddHours(4), "Paper sign-in sheet", false, false);

        Assert.Equal(AttendanceSource.HR, session.Source);
        Assert.Equal(AttendanceStatus.Corrected, session.Status);
        Assert.Equal(In.AddHours(4), session.CheckOutUtc);
    }

    [Theory]
    [InlineData(-60, 0, false)] // Ends when the session starts.
    [InlineData(-60, 1, true)]
    [InlineData(10, 20, true)] // Inside it.
    [InlineData(-60, 300, true)] // Around it.
    [InlineData(239, 300, true)]
    [InlineData(240, 300, false)] // Starts when the session ends.
    public void Overlaps_ComparesWholeMinutes(int startMinute, int endMinute, bool expected)
    {
        var session = AttendanceSession.CheckIn(1, Day, In.AddSeconds(20), false, false);
        session.CheckOut(In.AddHours(4).AddSeconds(45)); // The screen shows a session of exactly four hours.

        Assert.Equal(expected, session.Overlaps(In.AddMinutes(startMinute), In.AddMinutes(endMinute)));
    }

    [Fact]
    public void Overlaps_WithoutCheckOut_DependsOnTheStatus()
    {
        var session = AttendanceSession.CheckIn(1, Day, In, false, false);

        Assert.True(session.Overlaps(In.AddHours(2), In.AddHours(3))); // It goes on.
        Assert.False(session.Overlaps(In.AddHours(-2), In));

        session.MarkMissingCheckOut();

        Assert.False(session.Overlaps(In.AddHours(2), In.AddHours(3))); // Nobody knows when it ended.
        Assert.True(session.Overlaps(In.AddHours(-1), In.AddHours(1)));
    }
}
