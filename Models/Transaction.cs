namespace AIWealthSimulator.Models;

public class Transaction
{
    public long TransactionId { get; set; }
    public int ClientId { get; set; }
    public int FundId { get; set; }
    public string TransactionType { get; set; } = TransactionTypes.Purchase;
    public decimal Amount { get; set; }
    public decimal Units { get; set; }
    public decimal Nav { get; set; }
    public DateTime TransactionDate { get; set; }
    public string Status { get; set; } = "Completed";

    // Joined from MutualFunds for display.
    public string SchemeName { get; set; } = "";
}
