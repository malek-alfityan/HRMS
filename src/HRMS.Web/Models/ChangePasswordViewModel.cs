using System.ComponentModel.DataAnnotations;

namespace HRMS.Web.Models;

public sealed class ChangePasswordViewModel
{
    [Display(Name = "Current password")]
    [Required(ErrorMessage = "Please enter your current password.")]
    [StringLength(128, ErrorMessage = "The password must be 128 characters or fewer.")]
    [DataType(DataType.Password)]
    public string CurrentPassword { get; set; } = string.Empty;

    [Display(Name = "New password")]
    [Required(ErrorMessage = "Please enter a new password.")]
    [StringLength(128, MinimumLength = 8, ErrorMessage = "The new password must be between 8 and 128 characters.")]
    [DataType(DataType.Password)]
    public string NewPassword { get; set; } = string.Empty;

    [Display(Name = "Confirm new password")]
    [Required(ErrorMessage = "Please confirm the new password.")]
    [Compare(nameof(NewPassword), ErrorMessage = "The new password and its confirmation do not match.")]
    [DataType(DataType.Password)]
    public string ConfirmPassword { get; set; } = string.Empty;
}
