using System.ComponentModel.DataAnnotations;

using HRMS.Application.Employees;
using HRMS.Domain.Employees;

namespace HRMS.Web.Models;

/// <summary>A form that asks who takes over the direct reports of someone who leaves the department.</summary>
public interface IHandoverForm
{
    [Display(Name = "Their new direct manager")]
    int? ReportsManagerEmployeeId { get; }
}

/// <summary>Confirms an action on an employee. RowVersion is the version of the record that the page was opened with.</summary>
public class EmployeeActionViewModel
{
    public byte[] RowVersion { get; set; } = [];
}

public sealed class SuspendViewModel : EmployeeActionViewModel
{
    [Display(Name = "Last day of suspension")]
    public DateOnly? LastDay { get; set; }

    [Display(Name = "Reason")]
    [Required(ErrorMessage = "Please enter the reason.")]
    [StringLength(Employee.ReasonMaxLength, ErrorMessage = "The reason must be {1} characters or fewer.")]
    public string Reason { get; set; } = string.Empty;
}

public sealed class EndServiceViewModel : EmployeeActionViewModel, IHandoverForm
{
    [Display(Name = "Reason")]
    [Required(ErrorMessage = "Please choose the reason.")]
    public TerminationReason? Reason { get; set; }

    [Display(Name = "Last working day")]
    [Required(ErrorMessage = "Please enter the last working day.")]
    public DateOnly? LastWorkingDay { get; set; }

    [Display(Name = "Note")]
    [StringLength(Employee.ReasonMaxLength, ErrorMessage = "The note must be {1} characters or fewer.")]
    public string? Note { get; set; }

    [Display(Name = "Their new direct manager")]
    public int? ReportsManagerEmployeeId { get; set; }

    public ServiceEnd ToServiceEnd() => new(LastWorkingDay!.Value, Reason!.Value, Note, ReportsManagerEmployeeId);
}

public sealed class RenewContractViewModel : EmployeeActionViewModel
{
    [Display(Name = "New contract end date")]
    [Required(ErrorMessage = "Please enter the new contract end date.")]
    public DateOnly? NewContractEndDate { get; set; }
}
