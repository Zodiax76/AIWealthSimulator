using System.ComponentModel.DataAnnotations;

namespace AIWealthSimulator.ViewModels;

public class AdminClientSearchViewModel
{
    [StringLength(100), Display(Name = "Name, email, mobile, PAN or client code")]
    public string? SearchText { get; set; }

    [Display(Name = "KYC status")]
    public string? KycStatus { get; set; }

    [Display(Name = "Onboarding status")]
    public string? OnboardingStatus { get; set; }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;

    public List<ClientSearchResult> Results { get; set; } = [];
    public int TotalCount { get; set; }
    public int TotalPages => TotalCount == 0 ? 1 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

public class ClientSearchResult
{
    public int ClientId { get; set; }
    public string ClientCode { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Mobile { get; set; }
    public string? RiskProfile { get; set; }
    public string KycStatus { get; set; } = "";
    public string? PAN { get; set; }
    public string? OnboardingStatus { get; set; }
    public int? CurrentStep { get; set; }
    public DateTime CreatedAt { get; set; }
    public decimal CurrentValue { get; set; }
    public int TotalCount { get; set; }
}

public class AdminClientDetailViewModel
{
    public OnboardingViewModel Onboarding { get; set; } = new();
    public PortfolioViewModel? Portfolio { get; set; }
    public ReviewInput Review { get; set; } = new();
}

public class ReviewInput
{
    public int ClientId { get; set; }

    [Required, RegularExpression("^(approve|reject)$")]
    public string Decision { get; set; } = "approve";

    [StringLength(500)]
    public string? Remarks { get; set; }
}
