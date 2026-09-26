namespace AIWealthSimulator.Models;

public class BankDetails
{
    public int BankDetailsId { get; set; }
    public int ClientId { get; set; }
    public string AccountHolderName { get; set; } = "";
    public string BankName { get; set; } = "";
    /// <summary>Only the last four digits are kept; the full number is never stored.</summary>
    public string AccountNumberLast4 { get; set; } = "";
    public string IFSC { get; set; } = "";
    public string AccountType { get; set; } = "Savings";
    public bool IsPrimary { get; set; } = true;
    public DateTime CreatedAt { get; set; }
}
