using System.ComponentModel.DataAnnotations;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;

namespace AIWealthSimulator.ViewModels;

/// <summary>A client's portfolio. Every figure is worked out by the server; the AI only explains these numbers.</summary>
public class PortfolioViewModel
{
    public int ClientId { get; set; }
    public string ClientCode { get; set; } = "";
    public string ClientName { get; set; } = "";
    public string? ClientType { get; set; }
    public string? RiskProfile { get; set; }
    public string OnboardingStatus { get; set; } = "";

    public List<PortfolioHolding> Holdings { get; set; } = [];
    public List<Transaction> RecentTransactions { get; set; } = [];
    public List<AllocationSlice> Allocation { get; set; } = [];
    public List<Goal> Goals { get; set; } = [];
    public List<SipPlan> SipPlans { get; set; } = [];
    public ReadinessResult Readiness { get; set; } = new();
    /// <summary>Gains booked by all redemptions so far.</summary>
    public decimal RealizedGain { get; set; }

    /// <summary>What the units still held cost (average cost).</summary>
    public decimal TotalInvested => Holdings.Sum(h => h.InvestedAmount);
    public decimal CurrentValue => Holdings.Sum(h => h.CurrentValue);
    /// <summary>Unrealised gain: current value minus the cost of the units held.</summary>
    public decimal Gain => CurrentValue - TotalInvested;
    public decimal GainPercent => TotalInvested == 0 ? 0 : Math.Round(Gain / TotalInvested * 100, 2);
    public DateTime? NavDate => Holdings.Count == 0 ? null : Holdings.Max(h => h.NavDate);
    public decimal MonthlySipTotal => SipPlans.Where(p => p.Status == SipStatuses.Active).Sum(p => p.MonthlyAmount);
}

public record AllocationSlice(string AssetClass, decimal Value, decimal Percent);

/// <summary>The AI insights page: the health check, performance, movers and the model mix, all worked out by the server.</summary>
public class InsightsViewModel
{
    public required PortfolioViewModel Portfolio { get; init; }
    public required PortfolioPerformance Performance { get; init; }
    public required HealthReport Health { get; init; }
    public required Suggestions Suggestions { get; init; }
    public List<PortfolioHolding> Contributors { get; init; } = [];
    public List<PortfolioHolding> Detractors { get; init; } = [];
    /// <summary>Total returns: unrealised gain on what is held plus gains already booked.</summary>
    public decimal TotalReturns => Portfolio.Gain + Portfolio.RealizedGain;
}

public class GoalPlanViewModel
{
    public Goal Goal { get; set; } = new();
    public GoalProjection Projection { get; set; } = null!;
    /// <summary>Monthly SIP needed for an 80% chance; null when no realistic SIP gets there.</summary>
    public decimal? RequiredMonthlySip { get; set; }
    public PortfolioAssumptions Assumptions { get; set; } = null!;
    public IReadOnlyList<AllocationSlice> AllocationUsed { get; set; } = [];
    public bool UsesModelAllocation { get; set; }
    public WhatIf WhatIf { get; set; } = new();
    public string? RiskProfile { get; set; }
    public decimal CorpusToday { get; set; }
    /// <summary>First year on the chart (this year); the chart runs to StartYear + Projection.Years.</summary>
    public int StartYear { get; set; }
}

public class GoalInput
{
    public int GoalId { get; set; }

    [Required, StringLength(100)]
    public string Name { get; set; } = "";

    [Range(10_000, 1_000_000_000, ErrorMessage = "Enter a target between ₹10,000 and ₹100 crore.")]
    [Display(Name = "Cost in today's rupees")]
    public decimal TargetAmountToday { get; set; }

    [Range(2000, 2100), Display(Name = "Target year")]
    public int TargetYear { get; set; }

    [Range(0, 20), Display(Name = "Inflation (% a year)")]
    public decimal InflationPercent { get; set; } = 6;

    [Range(0, 10_000_000), Display(Name = "Monthly SIP (₹)")]
    public decimal MonthlySip { get; set; }

    [Range(0, 50), Display(Name = "SIP step-up (% a year)")]
    public decimal StepUpPercent { get; set; } = 5;

    [Range(0, 100), Display(Name = "Share of portfolio set aside (%)")]
    public decimal EarmarkPercent { get; set; } = 100;
}

public class SchemeListViewModel
{
    public string? RiskProfile { get; set; }
    public bool CanInvest { get; set; }
    public string? BlockedReason { get; set; }
    /// <summary>The funds (or stocks) that match the filter, in the chosen order.</summary>
    public List<SchemeRow> Schemes { get; set; } = [];
    public SchemeFilter Filter { get; set; } = new();
    /// <summary>How many there are before filtering.</summary>
    public int TotalCount { get; set; }
    public List<string> AssetClasses { get; set; } = [];
    public List<string> RiskLevels { get; set; } = [];
    public List<string> FundHouses { get; set; } = [];
    public List<string> Categories { get; set; } = [];
}

/// <summary>A fund or stock in the explorer, with its 1-year and 3-year (a year) synthetic returns.</summary>
public record SchemeRow(MutualFundScheme Scheme, bool IsSuitable, decimal HeldValue, decimal? OneYearReturnPercent, decimal? ThreeYearReturnPercent = null);

/// <summary>
/// The explorer's search and filters, from the query string so a search can be bookmarked. Sort is one of
/// return1y (default), return3y, expense, name or risk.
/// </summary>
public record SchemeFilter(string? Q = null, string? AssetClass = null, string? Risk = null, string? House = null, string? Category = null, string? Sort = null)
{
    public static readonly (string Key, string Label)[] Sorts =
        [("return1y", "1-year return"), ("return3y", "3-year return"), ("expense", "Lowest cost"), ("risk", "Lowest risk"), ("name", "Name")];

    public bool IsFiltered => !string.IsNullOrWhiteSpace(Q) || AssetClass is { Length: > 0 } || Risk is { Length: > 0 } || House is { Length: > 0 } || Category is { Length: > 0 };
}

public class SchemeDetailViewModel
{
    public MutualFundScheme Scheme { get; set; } = new();
    public List<NavPoint> History { get; set; } = [];
    public string Range { get; set; } = "1Y";
    /// <summary>Point-to-point returns over 1 month, 6 months, 1 year and 3 years (annualised above 1 year).</summary>
    public List<(string Period, decimal? ReturnPercent)> Returns { get; set; } = [];
    public decimal HeldUnits { get; set; }
    public decimal HeldValue { get; set; }
    public bool IsSuitable { get; set; }
    public bool CanInvest { get; set; }
    public string? RiskProfile { get; set; }
    /// <summary>The "AI perspective": what the simulator's data says about it against its peers (<see cref="FundPerspective"/>).</summary>
    public List<PerspectiveItem> Perspective { get; set; } = [];
}

/// <summary>Compare 2 or 3 funds or stocks: prices rebased to 100 at the start of the period, and their key facts side by side.</summary>
public class CompareViewModel
{
    public const int MaxItems = 3;
    public List<CompareItem> Items { get; set; } = [];
    public string Range { get; set; } = "1Y";
    public List<string> Labels { get; set; } = [];
    /// <summary>Everything that can be compared, for the pickers.</summary>
    public List<MutualFundScheme> Catalogue { get; set; } = [];
}

/// <summary>One instrument in a comparison. Rebased[i] is the price on Labels[i] as a multiple of 100 at the start.</summary>
public record CompareItem(MutualFundScheme Scheme, SchemeReturns Returns, decimal HeldValue, bool IsSuitable, List<decimal> Rebased);

/// <summary>A buy or redeem order form. The amount is checked again on the server against the scheme's rules.</summary>
public class TradeInput
{
    public int SchemeId { get; set; }

    [Required, RegularExpression("^(Purchase|Redemption)$")]
    public string TransactionType { get; set; } = TransactionTypes.Purchase;

    [Range(0, 10_000_000, ErrorMessage = "Enter an amount up to ₹1 crore.")]
    [Display(Name = "Amount (₹)")]
    public decimal Amount { get; set; }

    /// <summary>Stocks only: the number of whole shares to buy or sell (the amount is shares x price).</summary>
    [Range(0, 1_000_000, ErrorMessage = "Enter up to 10 lakh shares."), Display(Name = "Number of shares")]
    public int? Quantity { get; set; }

    [Display(Name = "Redeem all my units")]
    public bool RedeemAll { get; set; }

    [Display(Name = "I understand this scheme is riskier than my risk profile")]
    public bool AcknowledgeRisk { get; set; }

    // Display only; filled by the service.
    public MutualFundScheme? Scheme { get; set; }
    public decimal HeldValue { get; set; }
    public decimal HeldUnits { get; set; }
    public string? RiskProfile { get; set; }
    public bool IsSuitable { get; set; } = true;
}

public class SipInput
{
    [Range(1, int.MaxValue, ErrorMessage = "Choose a scheme.")]
    public int SchemeId { get; set; }

    [Range(100, 1_000_000, ErrorMessage = "Enter a monthly amount between ₹100 and ₹10 lakh."), Display(Name = "Monthly amount (₹)")]
    public decimal MonthlyAmount { get; set; } = 5000;

    [Range(1, 28, ErrorMessage = "Choose a day from 1 to 28."), Display(Name = "Day of the month")]
    public int DayOfMonth { get; set; } = 5;

    [Required, DataType(DataType.Date), Display(Name = "First instalment")]
    public DateTime? StartDate { get; set; }

    [Display(Name = "I understand this scheme is riskier than my risk profile")]
    public bool AcknowledgeRisk { get; set; }
}

public class SipPageViewModel
{
    public List<SipPlan> Plans { get; set; } = [];
    public List<MutualFundScheme> Schemes { get; set; } = [];
    public SipInput Input { get; set; } = new();
    public int DueInstalments { get; set; }
    public bool CanInvest { get; set; }
    public string? BlockedReason { get; set; }
    public string? RiskProfile { get; set; }
}

public class TransactionListViewModel
{
    public List<Transaction> Transactions { get; set; } = [];
    [DataType(DataType.Date)] public DateTime? From { get; set; }
    [DataType(DataType.Date)] public DateTime? To { get; set; }
    public string? Type { get; set; }
    public decimal TotalBought => Transactions.Where(t => t.TransactionType != TransactionTypes.Redemption).Sum(t => t.Amount);
    public decimal TotalRedeemed => Transactions.Where(t => t.TransactionType == TransactionTypes.Redemption).Sum(t => t.Amount);
    public decimal RealizedGain => Transactions.Sum(t => t.RealizedGain ?? 0);

    public const int PageSize = 25;
    public int Page { get; set; } = 1;
    public int PageCount => Math.Max(1, (Transactions.Count + PageSize - 1) / PageSize);
    /// <summary>The rows on the current page; the totals above use every matching transaction.</summary>
    public IEnumerable<Transaction> PageRows => Transactions.Skip((Math.Clamp(Page, 1, PageCount) - 1) * PageSize).Take(PageSize);
}

/// <summary>The five-question risk questionnaire. Each answer scores 1 (cautious) to 4 (adventurous).</summary>
public class RiskProfileInput
{
    [Range(1, 4, ErrorMessage = "Answer every question.")] public int Horizon { get; set; }
    [Range(1, 4, ErrorMessage = "Answer every question.")] public int Reaction { get; set; }
    [Range(1, 4, ErrorMessage = "Answer every question.")] public int Experience { get; set; }
    [Range(1, 4, ErrorMessage = "Answer every question.")] public int IncomeStability { get; set; }
    [Range(1, 4, ErrorMessage = "Answer every question.")] public int Goal { get; set; }

    public int Score => Horizon + Reaction + Experience + IncomeStability + Goal;

    public static readonly (string Property, string Question, string[] Answers)[] Questions =
    [
        (nameof(Horizon), "When will you need most of this money?", ["Within 1 year", "In 1 to 3 years", "In 3 to 7 years", "After more than 7 years"]),
        (nameof(Reaction), "Your investments fall 20% in a month. What do you do?", ["Sell everything", "Sell some", "Wait", "Invest more"]),
        (nameof(Experience), "How much investing have you done?", ["None", "Only fixed deposits", "Some mutual funds", "Shares and funds for years"]),
        (nameof(IncomeStability), "How steady is your income?", ["Uncertain", "Somewhat steady", "Steady", "Very steady, with savings set aside"]),
        (nameof(Goal), "What matters most to you?", ["Never losing money", "Beating fixed deposits", "Steady growth", "Highest long-term growth"]),
    ];
}
