using System.ComponentModel.DataAnnotations;

using HRMS.Application.Common;
using HRMS.Application.Identity;

namespace HRMS.Web.Models;

public sealed record AccountListViewModel(PagedList<AccountListItem> Accounts, AccountQuery Query)
{
    public bool IsFiltered =>
        !string.IsNullOrWhiteSpace(Query.Search) || !string.IsNullOrEmpty(Query.Role) || Query.Status != AccountStatusFilter.All;
}

public sealed class AccountCreateViewModel
{
    [Display(Name = "Employee")]
    public int? EmployeeId { get; set; }

    [Display(Name = "Role")]
    [Required(ErrorMessage = "Please choose a role.")]
    public string Role { get; set; } = string.Empty;

    [Display(Name = "Email")]
    [Required(ErrorMessage = "Please enter the email address.")]
    [EmailAddress(ErrorMessage = UserMessages.AccountEmailNotValid)]
    [StringLength(256, ErrorMessage = "The email must be {1} characters or fewer.")]
    public string Email { get; set; } = string.Empty;

    [Display(Name = "Temporary password")]
    [Required(ErrorMessage = "Please enter a temporary password.")]
    [StringLength(128, MinimumLength = 8, ErrorMessage = "The password must be between 8 and 128 characters.")]
    [DataType(DataType.Password)]
    public string TemporaryPassword { get; set; } = string.Empty;

    public NewAccount ToAccount() => new(EmployeeId, Role, Email, TemporaryPassword);
}

// The page of one account has three forms. Their field names differ, so an error appears in the right one.

public sealed class ChangeRoleViewModel
{
    [Display(Name = "Role")]
    [Required(ErrorMessage = "Please choose a role.")]
    public string Role { get; set; } = string.Empty;
}

public sealed class ResetPasswordViewModel
{
    [Display(Name = "Temporary password")]
    [Required(ErrorMessage = "Please enter a temporary password.")]
    [StringLength(128, MinimumLength = 8, ErrorMessage = "The password must be between 8 and 128 characters.")]
    [DataType(DataType.Password)]
    public string TemporaryPassword { get; set; } = string.Empty;
}

public sealed class LinkAccountViewModel
{
    [Display(Name = "New employee record")]
    [Required(ErrorMessage = "Please choose the new employee record.")]
    public int? EmployeeId { get; set; }

    [Display(Name = "Temporary password")]
    [Required(ErrorMessage = "Please enter a temporary password.")]
    [StringLength(128, MinimumLength = 8, ErrorMessage = "The password must be between 8 and 128 characters.")]
    [DataType(DataType.Password)]
    public string LinkPassword { get; set; } = string.Empty;
}
