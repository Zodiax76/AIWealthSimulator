namespace AIWealthSimulator.Models;

public class ClientKYC
{
    public int ClientId { get; set; }
    public string PAN { get; set; } = "";
    public string AadhaarLast4 { get; set; } = "";
    public string KycStatus { get; set; } = KycStatuses.Submitted;
    public DateTime SubmittedAt { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public int? VerifiedByUserId { get; set; }
    public string? Remarks { get; set; }
}
