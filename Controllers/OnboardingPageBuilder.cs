using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;

namespace AIWealthSimulator.Controllers;

/// <summary>Builds onboarding pages for both the client's wizard and the admin's Assist Client screens.</summary>
public sealed class OnboardingPageBuilder(IClientRepository clients, IOnboardingRepository onboarding, TimeProvider clock)
{
    public async Task<T?> BuildAsync<T>(int clientId, int step, bool isAssist, Action<T, ClientProfile>? fill = null) where T : OnboardingPage, new()
    {
        var profile = await clients.GetProfileAsync(clientId);
        if (profile is null) return null;
        var today = IndiaTime.Today(clock);
        var page = new T
        {
            Profile = profile,
            Steps = OnboardingRequirements.Steps(profile, today),
            Readiness = ReadinessService.Evaluate(profile, today),
            ActiveStep = step,
            IsAssist = isAssist,
            FormBase = isAssist ? $"/Admin/Assist/{clientId}" : "/Onboarding",
            CanEdit = isAssist ? profile.Onboarding.Status != OnboardingStatuses.Rejected : OnboardingStatuses.ClientCanEdit(profile.Onboarding.Status),
        };
        fill?.Invoke(page, profile);
        return page;
    }

    public Task<KycPage?> KycAsync(int clientId, bool isAssist, KycInput? posted = null) =>
        BuildAsync<KycPage>(clientId, 2, isAssist, (page, p) => page.Input = posted ?? OnboardingForms.Kyc(p));

    public Task<PersonalPage?> PersonalAsync(int clientId, bool isAssist, PersonalInput? posted = null, HolderInput? postedHolder = null, NriInput? postedNri = null) =>
        BuildAsync<PersonalPage>(clientId, 3, isAssist, (page, p) =>
        {
            page.Input = posted ?? OnboardingForms.Personal(p);
            page.Nri = postedNri ?? OnboardingForms.Nri(p);
            page.JointHolders = p.JointHolders.Select(OnboardingForms.Holder).ToList();
            page.Guardian = postedHolder?.HolderRole == HolderRoles.Guardian ? postedHolder
                : p.Guardian is { } g ? OnboardingForms.Holder(g) : new HolderInput { HolderRole = HolderRoles.Guardian };
            var nextRole = p.JointHolders.Count() switch { 0 => HolderRoles.Second, 1 => HolderRoles.Third, _ => null };
            page.NewJointHolder = postedHolder is not null && postedHolder.HolderRole != HolderRoles.Guardian && p.Holders.All(h => h.HolderRole != postedHolder.HolderRole)
                ? postedHolder
                : nextRole is null ? null : new HolderInput { HolderRole = nextRole };
            // A posted edit of an existing joint holder goes back into its own form.
            if (postedHolder is not null && postedHolder.HolderRole != HolderRoles.Guardian)
            {
                var i = page.JointHolders.FindIndex(h => h.HolderRole == postedHolder.HolderRole);
                if (i >= 0) page.JointHolders[i] = postedHolder;
            }
        });

    public Task<NomineesPage?> NomineesAsync(int clientId, bool isAssist, NomineeInput? posted = null, int? editId = null) =>
        BuildAsync<NomineesPage>(clientId, 4, isAssist, (page, p) =>
        {
            var editing = editId is { } id ? p.Nominees.FirstOrDefault(n => n.NomineeId == id) : null;
            page.Input = posted ?? (editing is not null ? OnboardingForms.Nominee(editing) : new NomineeInput { SharePercent = Math.Max(0, 100 - p.Nominees.Sum(n => n.SharePercent)) });
        });

    public Task<BankPage?> BankAsync(int clientId, bool isAssist, BankInput? posted = null) =>
        BuildAsync<BankPage>(clientId, 5, isAssist, (page, p) => page.Input = posted ?? OnboardingForms.Bank(p));

    public Task<DocumentsPage?> DocumentsAsync(int clientId, bool isAssist) => BuildAsync<DocumentsPage>(clientId, 6, isAssist);

    public async Task<ReviewPage?> ReviewAsync(int clientId, bool isAssist)
    {
        var page = await BuildAsync<ReviewPage>(clientId, 7, isAssist);
        if (page is null) return null;
        page.History = await onboarding.GetHistoryAsync(clientId);
        page.PendingConfirmations = PendingConfirmations(await onboarding.GetAssistanceAsync(clientId));
        return page;
    }

    public static List<IGrouping<Guid, AssistanceEntry>> PendingConfirmations(IEnumerable<AssistanceEntry> log) =>
        log.Where(e => e.RequiresClientConfirmation && e.ClientResponse is null).GroupBy(e => e.BatchId).ToList();
}
