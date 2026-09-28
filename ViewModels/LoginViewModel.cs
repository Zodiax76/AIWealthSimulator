using System.ComponentModel.DataAnnotations;
using AIWealthSimulator.Models;

namespace AIWealthSimulator.ViewModels;

public class LoginViewModel
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = "";

    [Required, DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Display(Name = "Keep me signed in")]
    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }

    /// <summary>Which sign-in page this is. Set by the controller, never taken from the form.</summary>
    public string Role { get; set; } = Roles.Client;

    public bool IsAdmin => Role == Roles.Admin;
}
