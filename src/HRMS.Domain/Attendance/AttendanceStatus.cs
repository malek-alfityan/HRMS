namespace HRMS.Domain.Attendance;

public enum AttendanceStatus
{
    /// <summary>Checked in, not checked out yet.</summary>
    Open = 1,
    Complete = 2,

    /// <summary>Still open after its work day ended; HR has to correct it.</summary>
    MissingCheckOut = 3,

    /// <summary>Times were entered or fixed by HR.</summary>
    Corrected = 4,
}
