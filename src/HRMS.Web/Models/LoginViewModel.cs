using System.ComponentModel.DataAnnotations;

namespace HRMS.Web.Models;

public sealed class LoginViewModel
{
    [Display(Name = "Email address")]
    [Required(ErrorMessage = "Please enter your email address.")]
    [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
    [StringLength(256, ErrorMessage = "Please enter a valid email address.")]
    public string Email { get; set; } = string.Empty;

    [Display(Name = "Password")]
    [Required(ErrorMessage = "Please enter your password.")]
    [StringLength(128, ErrorMessage = "The password must be 128 characters or fewer.")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    /// <summary>The page the user asked for before being sent here.</summary>
    public string? ReturnUrl { get; set; }
}
