namespace AIWealthSimulator.Models;

public class Onboarding
{
    public int OnboardingId { get; set; }
    public int ClientId { get; set; }
    public int CurrentStep { get; set; } = (int)OnboardingStep.PersonalDetails;
    public string Status { get; set; } = OnboardingStatuses.InProgress;
    public DateTime StartedAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? ReviewRemarks { get; set; }

    public bool IsLocked => Status is OnboardingStatuses.Submitted or OnboardingStatuses.Approved;
}
