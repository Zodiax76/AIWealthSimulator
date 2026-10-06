using System.ComponentModel.DataAnnotations;
using AIWealthSimulator.Models;

namespace AIWealthSimulator.ViewModels;

/// <summary>The change-password form on Profile and settings. The new password follows the registration rules.</summary>
public class ChangePasswordViewModel
{
    [Required, DataType(DataType.Password), Display(Name = "Current password")]
    public string CurrentPassword { get; set; } = "";

    [Required, DataType(DataType.Password), StringLength(100, MinimumLength = 8), Display(Name = "New password")]
    [RegularExpression(@"^(?=.*[A-Za-z])(?=.*\d).+$", ErrorMessage = "Use at least one letter and one number.")]
    public string NewPassword { get; set; } = "";

    [Required, DataType(DataType.Password), Compare(nameof(NewPassword), ErrorMessage = "The new passwords do not match.")]
    [Display(Name = "Confirm new password")]
    public string ConfirmNewPassword { get; set; } = "";
}

/// <summary>Profile and settings: who is signed in, their account, and the change-password form.</summary>
public class ProfilePageViewModel
{
    public required User User { get; init; }
    /// <summary>For a client: the profile (UCC, status, risk profile). Null for an admin.</summary>
    public ClientProfile? Client { get; init; }
    public ChangePasswordViewModel Password { get; init; } = new();
}
