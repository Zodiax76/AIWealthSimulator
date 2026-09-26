namespace AIWealthSimulator.Models;

public class Nominee
{
    public int NomineeId { get; set; }
    public int ClientId { get; set; }
    public string FullName { get; set; } = "";
    public string Relationship { get; set; } = "";
    public DateTime DateOfBirth { get; set; }
    public decimal SharePercent { get; set; }
}
