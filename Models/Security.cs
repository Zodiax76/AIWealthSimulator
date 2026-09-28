namespace AIWealthSimulator.Models;

/// <summary>A login (table dbo.Users). Admins and clients are both users; <see cref="RoleName"/> tells them apart.</summary>
public class User
{
    public int UserId { get; set; }
    public string RoleName { get; set; } = Roles.Client;
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Mobile { get; set; }
    /// <summary>A salted PBKDF2 hash from ASP.NET Core's PasswordHasher. The password itself is never stored.</summary>
    public string PasswordHash { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public int FailedLoginCount { get; set; }
    public DateTime? LockoutEndsAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? LastLoginAt { get; set; }
}

/// <summary>Everything step 1 (registration) collects. Creates a Users, Clients and ClientOnboarding row together.</summary>
public record NewClientRegistration(string FullName, string Email, string Mobile, string PasswordHash, DateTime CreatedAt);
