using System.ComponentModel.DataAnnotations;

using HRMS.Application.Employees;
using HRMS.Domain.Employees;

namespace HRMS.Web.Models;

/// <summary>The form for a transfer, a promotion or a change of manager.</summary>
public sealed class TransferViewModel : IHandoverForm
{
    [Display(Name = "Type of change")]
    [Required(ErrorMessage = "Please choose the type of change.")]
    public EmploymentChangeReason? Reason { get; set; }

    [Display(Name = "Effective date")]
    [Required(ErrorMessage = "Please enter the effective date.")]
    public DateOnly? EffectiveDate { get; set; }

    [Display(Name = "Department")]
    [Required(ErrorMessage = "Please choose a department.")]
    public int? DepartmentId { get; set; }

    [Display(Name = "Position")]
    [Required(ErrorMessage = "Please choose a position.")]
    public int? PositionId { get; set; }

    [Display(Name = "Direct manager")]
    public int? ManagerEmployeeId { get; set; }

    [Display(Name = "Their new direct manager")]
    public int? ReportsManagerEmployeeId { get; set; }

    /// <summary>The version of the record that this form was opened with; see IEmployeeAssignments.ChangeAsync.</summary>
    public byte[] RowVersion { get; set; } = [];

    public AssignmentChange ToChange() => new(
        Reason!.Value, EffectiveDate!.Value, DepartmentId!.Value, PositionId!.Value, ManagerEmployeeId, ReportsManagerEmployeeId);

    public static TransferViewModel From(CurrentAssignment current, DateOnly today) => new()
    {
        EffectiveDate = today,
        DepartmentId = current.DepartmentId,
        PositionId = current.PositionId,
        ManagerEmployeeId = current.ManagerEmployeeId,
        RowVersion = current.RowVersion,
    };
}
