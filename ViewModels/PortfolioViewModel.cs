using System.ComponentModel.DataAnnotations;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;

namespace AIWealthSimulator.ViewModels;

public class PortfolioViewModel
{
    public int ClientId { get; set; }
    public string ClientCode { get; set; } = "";
    public string ClientName { get; set; } = "";
    public string? RiskProfile { get; set; }
    public string OnboardingStatus { get; set; } = "";

    public List<PortfolioHolding> Holdings { get; set; } = [];
    public List<Transaction> RecentTransactions { get; set; } = [];
    public List<AllocationSlice> Allocation { get; set; } = [];
    public List<Goal> Goals { get; set; } = [];
    public ReadinessResult Readiness { get; set; } = new();

    public decimal TotalInvested => Holdings.Sum(h => h.InvestedAmount);
    public decimal CurrentValue => Holdings.Sum(h => h.CurrentValue);
    public decimal Gain => CurrentValue - TotalInvested;
    public decimal GainPercent => TotalInvested == 0 ? 0 : Math.Round(Gain / TotalInvested * 100, 2);
    public DateTime? NavDate => Holdings.Count == 0 ? null : Holdings.Max(h => h.NavDate);
}

public record AllocationSlice(string AssetClass, decimal Value, decimal Percent);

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
