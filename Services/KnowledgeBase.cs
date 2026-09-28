using System.Text.RegularExpressions;

namespace AIWealthSimulator.Services;

public record KnowledgeArticle(string Id, string Title, string[] Keywords, string Body);

/// <summary>
/// Approved explanations the AI may quote for concepts (riskometer, ELSS, capital gains...).
/// The model answers "what is" questions from here instead of from its own memory.
/// Tax and regulatory entries describe the rules as this simulator models them; they are not advice.
/// </summary>
public static partial class KnowledgeBase
{
    public static IReadOnlyList<KnowledgeArticle> Articles { get; } =
    [
        new("riskometer", "SEBI Riskometer", ["riskometer", "risk", "level", "label", "sebi"],
            "Every mutual fund scheme in India carries a riskometer with six levels: Low, Low to Moderate, Moderate, Moderately High, High and Very High. " +
            "Fund houses review the level every month based on what the scheme holds. In this simulator each risk profile has a ceiling: Conservative up to Low to Moderate, " +
            "Moderate up to Moderate, Balanced up to High, and Growth or Aggressive up to Very High. Buying a fund above the ceiling needs an extra confirmation."),
        new("fund-categories", "Mutual fund categories", ["category", "categories", "large", "mid", "small", "flexi", "cap", "hybrid", "types"],
            "SEBI groups schemes into equity, debt, hybrid, solution-oriented and other categories. Large-cap funds invest mainly in the 100 largest listed companies, " +
            "mid-cap funds in companies ranked 101 to 250, and small-cap funds in companies ranked 251 onwards. Flexi-cap funds can invest across all sizes. " +
            "Debt categories include liquid, corporate bond and gilt funds. Hybrid funds, such as balanced advantage funds, mix equity and debt."),
        new("sip", "SIP and step-up SIP", ["sip", "systematic", "monthly", "step", "stepup", "averaging", "instalment"],
            "A Systematic Investment Plan (SIP) invests a fixed amount at regular intervals, usually every month. Because the same amount buys more units when prices are low " +
            "and fewer when they are high, the average cost is smoothed over time (rupee cost averaging), and investing becomes a habit. A step-up SIP raises the amount each year, " +
            "for example by 10%, usually in line with income."),
        new("nav", "Net asset value (NAV)", ["nav", "net", "asset", "value", "unit", "price"],
            "NAV is the value of one unit of a scheme: the market value of its holdings minus liabilities, divided by the units outstanding. Most schemes publish it every business day, " +
            "and purchases and redemptions happen at the applicable NAV. A high NAV does not make a fund expensive; what matters is how the NAV changes over time."),
        new("expense-ratio", "Expense ratio, direct and regular plans", ["expense", "ratio", "ter", "fee", "cost", "direct", "regular", "growth", "idcw"],
            "The expense ratio (total expense ratio, TER) is the yearly fee a scheme charges, as a percentage of assets, taken out of the NAV daily. " +
            "Direct plans pay no distributor commission, so their expense ratio is lower than the regular plan of the same scheme. The growth option reinvests gains; " +
            "the IDCW option pays some out. The simulator's catalogue lists direct growth plans."),
        new("elss", "ELSS tax-saving funds", ["elss", "tax", "saving", "saver", "lock", "lockin", "80c"],
            "An Equity Linked Savings Scheme (ELSS) is an equity fund with a lock-in of three years from each investment, so every SIP instalment has its own three-year lock-in. " +
            "Under the old income-tax regime, up to ₹1.5 lakh a year invested in ELSS can be claimed under Section 80C. The new tax regime does not offer this deduction. " +
            "Check the current rules before relying on this."),
        new("capital-gains", "Capital gains tax on mutual funds", ["capital", "gains", "gain", "tax", "taxed", "ltcg", "stcg", "long", "short", "term", "112a"],
            "As this simulator models FY 2026-27: for equity-oriented funds, gains on units held for more than 12 months are long-term and taxed at 12.5% on gains above ₹1.25 lakh a year; " +
            "gains on units held for 12 months or less are short-term and taxed at 20%. Gains on debt funds bought on or after 1 April 2023 are taxed at the investor's income-tax slab rate, " +
            "however long they are held. This is illustrative, not tax advice."),
        new("exit-load", "Exit load", ["exit", "load", "redeem", "redemption", "early", "penalty"],
            "An exit load is a fee some schemes charge when units are redeemed within a set period, for example 1% within one year for many equity funds. " +
            "It is deducted from the redemption amount. Liquid funds have a small graded exit load during the first seven days. The simulator does not apply exit loads."),
        new("kyc", "KYC for mutual funds", ["kyc", "pan", "aadhaar", "kra", "verification", "identity"],
            "Know Your Customer (KYC) is required before investing in mutual funds. It uses your PAN plus identity and address proof, and is recorded with a KYC Registration Agency (KRA), " +
            "so it is done once and works across fund houses. In this simulator you enter a synthetic demo PAN and date of birth, upload demo documents, and operations reviews each " +
            "section. Nothing is checked against real government or KRA databases."),
        new("client-types", "Client types: Individual, Joint, NRE/NRO and Minor", ["client", "type", "joint", "nri", "nre", "nro", "minor", "guardian", "holder"],
            "In this simulator an Individual account has one holder. A Joint account has up to three adult holders, each with their own PAN, held either jointly or 'anyone or survivor'. " +
            "An NRE/NRO account is for a non-resident Indian and needs the country of residence, an overseas address, a passport and an NRE or NRO bank account: NRE money can be taken " +
            "abroad freely, while NRO is for income earned in India. A Minor account belongs to a child under 18 and is operated by a guardian (a parent or a court-appointed guardian); " +
            "nomination isn't allowed on it. These are the simulator's educational rules, not regulatory requirements."),
        new("invested-vs-current", "Invested amount and current value", ["invested", "current", "value", "cost", "worth", "difference", "portfolio"],
            "The invested amount is what you paid for the units you still hold. The current value is those units multiplied by today's NAV. The difference is your unrealised gain " +
            "(or loss): it exists only on paper until you redeem. When you redeem part of a holding, the simulator uses average cost: the units sold take their share of what the " +
            "holding cost, so the invested amount falls by that cost, not by the amount you received."),
        new("realised-gains", "Realised and unrealised gains", ["realised", "realized", "unrealised", "unrealized", "booked", "profit", "loss", "redeem"],
            "An unrealised gain is the rise in value of units you still hold. A realised gain is booked when you redeem: the amount received minus the average cost of the units sold. " +
            "The simulator shows both. Only realised gains are taxed, when you redeem."),
        new("synthetic-nav", "The simulator's NAV data", ["synthetic", "nav", "history", "data", "price", "real", "market", "chart"],
            "Every NAV in this simulator is synthetic: it is generated by a fixed formula (a random walk with each scheme's own growth and volatility settings), one value per business " +
            "day since 2 January 2023. The same date always gives the same NAV. It lets you practise reading NAV charts and returns, but it is not real market data and predicts nothing."),
        new("nomination", "Nominees", ["nominee", "nomination", "nominate", "death", "share"],
            "A nominee receives your mutual fund units if you die. SEBI requires investors either to add nominees or to opt out explicitly. " +
            "When there are several nominees, their shares must add up to 100%. The simulator allows up to three nominees; a nominee under 18 needs a guardian's name."),
        new("diversification", "Diversification and concentration", ["diversification", "diversify", "concentration", "concentrated", "spread"],
            "Diversification means spreading money across asset classes, fund categories and schemes, so one bad outcome does less damage. Concentration is the opposite: " +
            "a large share in one fund or category. The simulator flags a single fund above 35% of the portfolio, or equity well above the ceiling for your risk profile."),
        new("volatility", "Volatility", ["volatility", "volatile", "standard", "deviation", "swing", "fluctuation"],
            "Volatility measures how much returns swing from year to year, as the standard deviation of annual returns. The simulator estimates a portfolio's volatility from each " +
            "asset class's volatility and the correlations between them, which is why a mix of equity and debt is less volatile than equity alone."),
        new("value-at-risk", "Value at risk (VaR)", ["var", "value", "risk", "loss", "worst", "95"],
            "One-year 95% value at risk estimates a loss that should be exceeded in only about one year in twenty. The simulator approximates it as portfolio value × " +
            "(1.645 × volatility − expected return), assuming returns follow a normal distribution. It is not the worst case: real crashes can be bigger, which is what stress tests explore."),
        new("monte-carlo", "How goal projections work (Monte Carlo)", ["monte", "carlo", "simulation", "probability", "chance", "projection", "paths"],
            "The simulator runs 2,000 possible market paths month by month, using log-normal returns with the portfolio's expected return and volatility and adding your SIPs. " +
            "The chance of reaching a goal is the share of paths that end at or above the target, inflated to the goal year. The same inputs always give the same result. " +
            "The return assumptions are illustrative long-run figures, not a forecast."),
        new("rebalancing", "Rebalancing", ["rebalance", "rebalancing", "drift", "target", "reset"],
            "Rebalancing brings a portfolio back to its target mix by trimming what has grown overweight and adding to what is underweight. It keeps risk in line with your profile. " +
            "Selling can trigger capital gains tax and exit loads, so many investors rebalance once a year, or when an asset class drifts more than about five percentage points."),
        new("asset-allocation", "Asset allocation by risk profile", ["allocation", "asset", "mix", "model", "portfolio", "equity", "debt", "gold"],
            "Asset allocation is how money is split between equity, hybrid, debt, gold and liquid funds. The simulator's model mixes are: Conservative 20% equity, 10% hybrid, 55% debt, 5% gold, 10% liquid; " +
            "Moderate 35/15/40/5/5; Balanced 50/10/30/7/3; Growth 65/10/15/7/3; Aggressive 80/5/7/5/3. More equity means higher expected returns and bigger swings."),
        new("emergency-fund", "Emergency fund and liquid funds", ["emergency", "fund", "liquid", "cash", "safety", "buffer"],
            "An emergency fund of three to six months of expenses, kept in a savings account or liquid fund, should come before long-term investing. " +
            "Liquid funds invest in debt instruments that mature within 91 days, so their value moves very little, and redemptions usually arrive the next business day."),
        new("inflation", "Inflation and goal planning", ["inflation", "inflated", "future", "cost", "education", "real"],
            "Goals are planned in today's rupees and grown to the target year with inflation: cost today × (1 + inflation) ^ years. At 6% a year, costs roughly double in 12 years. " +
            "Education costs in India have tended to rise faster than general inflation, which is why education goals often use 8% or more."),
        new("stress-test", "Stress tests", ["stress", "crash", "shock", "scenario", "2008", "stagflation", "rupee"],
            "A stress test applies an instant shock to each asset class and shows the rupee impact on your holdings. The simulator's scenarios are a 2008-style equity crash, " +
            "a 2% rise in interest rates, the rupee falling 12%, and stagflation. They are simplified: real crises unfold over months and hit individual funds differently."),
    ];

    private static readonly HashSet<string> StopWords =
        ["what", "is", "a", "an", "the", "of", "how", "does", "do", "in", "for", "to", "and", "my", "me", "i", "are", "explain", "tell", "about", "on", "with", "it", "this", "why", "can"];

    public static List<KnowledgeArticle> Search(string query, int take = 2)
    {
        var tokens = Words().Matches(query.ToLowerInvariant()).Select(m => m.Value).Where(w => !StopWords.Contains(w)).Distinct().ToList();
        return Articles
            .Select(a => (Article: a, Score: tokens.Sum(t => Score(a, t))))
            .Where(x => x.Score >= 3)
            .OrderByDescending(x => x.Score)
            .Take(take)
            .Select(x => x.Article)
            .ToList();
    }

    // Keyword hits count most, then the title, then the body.
    private static int Score(KnowledgeArticle a, string token) =>
        (a.Keywords.Any(k => k == token || (token.Length >= 4 && (k.StartsWith(token) || token.StartsWith(k)))) ? 3 : 0)
        + (a.Title.Contains(token, StringComparison.OrdinalIgnoreCase) ? 2 : 0)
        + (token.Length >= 4 && a.Body.Contains(token, StringComparison.OrdinalIgnoreCase) ? 1 : 0);

    [GeneratedRegex(@"[a-z0-9]+")]
    private static partial Regex Words();
}
