using System.ComponentModel.DataAnnotations;
using AIWealthSimulator.Models;

namespace AIWealthSimulator.ViewModels;

public class FundListViewModel
{
    public string? RiskProfile { get; set; }
    public bool CanInvest { get; set; }
    public string? BlockedReason { get; set; }
    public List<FundRow> Funds { get; set; } = [];
}

public record FundRow(MutualFund Fund, bool IsSuitable, decimal HeldValue);

public class InvestmentViewModel
{
    public int FundId { get; set; }

    [Required, RegularExpression("^(Purchase|SIP|Redemption)$")]
    public string TransactionType { get; set; } = TransactionTypes.Purchase;

    // Purchases are also held to the fund's own minimum in PortfolioService; redemptions can be small.
    [Required, Range(1, 10_000_000, ErrorMessage = "Enter an amount between ₹1 and ₹1 crore.")]
    [Display(Name = "Amount (₹)")]
    public decimal Amount { get; set; }

    [Display(Name = "I understand this fund is riskier than my risk profile")]
    public bool AcknowledgeRisk { get; set; }

    // Display only; filled by the controller.
    public MutualFund? Fund { get; set; }
    public decimal HeldValue { get; set; }
    public string? RiskProfile { get; set; }
    public bool IsSuitable { get; set; } = true;
}
