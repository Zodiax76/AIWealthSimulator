namespace AIWealthSimulator.Models;

public class ClientPersonalDetails
{
    public int ClientId { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public DateTime DateOfBirth { get; set; }
    public string Gender { get; set; } = "";
    public string AddressLine { get; set; } = "";
    public string City { get; set; } = "";
    public string State { get; set; } = "";
    public string Pincode { get; set; } = "";
    public string Occupation { get; set; } = "";
    public string AnnualIncomeBand { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
}
