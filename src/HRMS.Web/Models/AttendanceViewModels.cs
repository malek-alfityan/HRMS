using System.ComponentModel.DataAnnotations;

using HRMS.Application.Attendance;
using HRMS.Application.Common;
using HRMS.Application.Organization;
using HRMS.Domain.Attendance;

namespace HRMS.Web.Models;

/// <param name="SeesOthers">False for an employee, who has only their own records: no names and no search.</param>
public sealed record AttendanceListViewModel(
    PagedList<AttendanceRecord> Records,
    IReadOnlyList<DepartmentOption> Departments,
    AttendanceQuery Query,
    bool SeesOthers,
    bool CanAdd,
    bool IsFiltered);

public class CorrectionViewModel
{
    [Display(Name = "Check-in")]
    [Required(ErrorMessage = "Please enter the check-in time.")]
    public TimeOnly? CheckIn { get; set; }

    [Display(Name = "Check-out")]
    [Required(ErrorMessage = "Please enter the check-out time.")]
    public TimeOnly? CheckOut { get; set; }

    [Display(Name = "Reason")]
    [Required(ErrorMessage = "Please enter the reason.")]
    [StringLength(AttendanceSession.CorrectionReasonMaxLength, ErrorMessage = "The reason must be {1} characters or fewer.")]
    public string Reason { get; set; } = string.Empty;

    /// <summary>The version of the record that the page was opened with.</summary>
    public byte[] RowVersion { get; set; } = [];

    public CorrectionInput ToInput() => new(CheckIn!.Value, CheckOut!.Value, Reason);
}

public sealed class AttendanceAddViewModel : CorrectionViewModel
{
    [Display(Name = "Employee")]
    [Required(ErrorMessage = "Please choose the employee.")]
    public int? EmployeeId { get; set; }

    [Display(Name = "Date")]
    [Required(ErrorMessage = "Please enter the date.")]
    public DateOnly? WorkDate { get; set; }
}
