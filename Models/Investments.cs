namespace AIWealthSimulator.Models;

// Tables in the "Investments" group of 02_CreateTables.sql, plus the buy/redeem arithmetic they share.

/// <summary>A fictional mutual fund scheme (dbo.MutualFundSchemes). Its NAVs are synthetic.</summary>
public class MutualFundScheme
{
    public int SchemeId { get; set; }
    public string SchemeCode { get; set; } = "";
    public string SchemeName { get; set; } = "";
    /// <summary>MutualFund or Stock (<see cref="InstrumentTypes"/>). Stocks share the price history, holdings and ledger with funds.</summary>
    public string InstrumentType { get; set; } = InstrumentTypes.MutualFund;
    public bool IsStock => InstrumentType == InstrumentTypes.Stock;
    public string FundHouse { get; set; } = "";
    public string Category { get; set; } = "";
    public string AssetClass { get; set; } = "";
    /// <summary>SEBI riskometer level, see <see cref="RiskLevels"/>.</summary>
    public string RiskLevel { get; set; } = "";
    public decimal ExpenseRatio { get; set; }
    public decimal MinInvestment { get; set; }
    public decimal MinSipAmount { get; set; }
    public string ExitLoad { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal StartNav { get; set; }
    public decimal SimulatedReturnPercent { get; set; }
    public decimal SimulatedVolatilityPercent { get; set; }
    public bool IsActive { get; set; } = true;

    // Latest NAV, from dbo.vw_LatestNav.
    public decimal Nav { get; set; }
    public DateTime NavDate { get; set; }
}

public record NavPoint(int SchemeId, DateTime NavDate, decimal Nav);

/// <summary>Units held in one scheme, valued at the latest NAV (usp_GetClientPortfolio).</summary>
public class PortfolioHolding
{
    public int ClientId { get; set; }
    public int SchemeId { get; set; }
    public decimal Units { get; set; }
    /// <summary>What the units still held cost (average-cost method).</summary>
    public decimal InvestedAmount { get; set; }
    /// <summary>Gains already booked by redemptions from this scheme.</summary>
    public decimal RealizedGain { get; set; }
    public DateTime UpdatedAt { get; set; }

    public string SchemeName { get; set; } = "";
    public string InstrumentType { get; set; } = InstrumentTypes.MutualFund;
    public bool IsStock => InstrumentType == InstrumentTypes.Stock;
    public string Category { get; set; } = "";
    public string AssetClass { get; set; } = "";
    public string RiskLevel { get; set; } = "";
    public decimal Nav { get; set; }
    public DateTime NavDate { get; set; }

    public decimal CurrentValue => Math.Round(Units * Nav, 2);
    /// <summary>Unrealised gain: current value minus the cost of the units held.</summary>
    public decimal Gain => CurrentValue - InvestedAmount;
    public decimal GainPercent => InvestedAmount == 0 ? 0 : Math.Round(Gain / InvestedAmount * 100, 2);
}

/// <summary>A row of the ledger (dbo.Transactions).</summary>
public class Transaction
{
    public long TransactionId { get; set; }
    public int ClientId { get; set; }
    public int SchemeId { get; set; }
    public string TransactionType { get; set; } = TransactionTypes.Purchase;
    public decimal Amount { get; set; }
    public decimal Units { get; set; }
    public decimal Nav { get; set; }
    public DateTime NavDate { get; set; }
    public decimal? CostOfUnitsSold { get; set; }
    public decimal? RealizedGain { get; set; }
    public int? SipPlanId { get; set; }
    public DateTime TransactionDate { get; set; }

    public string SchemeName { get; set; } = "";
    public string AssetClass { get; set; } = "";
}

public class SipPlan
{
    public int SipPlanId { get; set; }
    public int ClientId { get; set; }
    public int SchemeId { get; set; }
    public decimal MonthlyAmount { get; set; }
    public int DayOfMonth { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime NextInstalmentDate { get; set; }
    public string Status { get; set; } = SipStatuses.Active;
    public DateTime CreatedAt { get; set; }

    public string SchemeName { get; set; } = "";
    public int InstalmentsPaid { get; set; }
    public decimal TotalInvested { get; set; }
}

/// <summary>A simulated order: buy or redeem by amount, redeem everything, or one SIP instalment.</summary>
public record TradeRequest(int ClientId, int SchemeId, string TransactionType, decimal Amount, DateTime At, bool RedeemAll = false, int? SipPlanId = null);

public record TradeResult(long TransactionId, decimal Units, decimal Nav, DateTime NavDate, decimal Amount, decimal? RealizedGain);

/// <summary>The result of applying one order to a holding.</summary>
public record TradeOutcome(decimal Units, decimal Amount, decimal? CostOfUnitsSold, decimal? RealizedGain, decimal NewUnits, decimal NewInvested);

/// <summary>
/// Buy and redeem arithmetic, shared by the SQL repository and the in-memory demo store so both give identical
/// results. Units are rounded to 4 decimals and rupees to 2, as fund houses do.
/// </summary>
public static class TradeMath
{
    public static TradeOutcome Buy(decimal heldUnits, decimal invested, decimal amount, decimal nav)
    {
        if (amount <= 0) throw new BusinessRuleException("The amount must be more than zero.");
        var units = Math.Round(amount / nav, 4);
        if (units <= 0) throw new BusinessRuleException("The amount is too small to buy any units.");
        return new TradeOutcome(units, amount, null, null, heldUnits + units, invested + amount);
    }

    public static TradeOutcome Redeem(decimal heldUnits, decimal invested, decimal amount, decimal nav, bool redeemAll)
    {
        if (heldUnits <= 0) throw new BusinessRuleException("You don't hold any units of this scheme.");
        decimal units;
        if (redeemAll)
        {
            units = heldUnits;
            amount = Math.Round(heldUnits * nav, 2);
        }
        else
        {
            if (amount <= 0) throw new BusinessRuleException("The amount must be more than zero.");
            units = Math.Round(amount / nav, 4);
            // Value held is shown rounded to the paisa, so "redeem the value shown" can land a hair above or below the
            // units held. Within one paisa's worth, sell exactly what is held instead of failing or leaving dust.
            if (Math.Abs(heldUnits - units) <= 0.01m / nav + 0.0001m) units = heldUnits;
            if (units > heldUnits)
                throw new BusinessRuleException($"You can redeem up to {Math.Round(heldUnits * nav, 2):N2} rupees from this scheme.");
        }
        if (units <= 0) throw new BusinessRuleException("The amount is too small to redeem any units.");

        // Average cost: the units sold take their share of what the holding cost.
        var cost = units == heldUnits ? invested : Math.Round(invested * units / heldUnits, 2);
        return new TradeOutcome(units, amount, cost, amount - cost, heldUnits - units, invested - cost);
    }
}
