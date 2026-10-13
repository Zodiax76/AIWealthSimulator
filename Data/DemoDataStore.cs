using System.Data;
using System.Reflection;
using AIWealthSimulator.Models;

namespace AIWealthSimulator.Data;

/// <summary>
/// The whole database in memory: all seven repositories, thread-safe, applying the same rules as the SQL tables,
/// constraints and transactions (unique email and PAN, one current document per type, status moves that check the
/// current status, trades that can't oversell). Used by the tests, and by the exe when SQL Server isn't installed;
/// <see cref="DemoSeeder"/> fills it with the same demo data as 03_SeedDemoData.sql. Changes last until the app stops.
/// Every read returns copies, so nothing outside can change the stored objects by accident.
/// </summary>
public sealed partial class DemoDataStore : IUserRepository, IClientRepository, IOnboardingRepository, IAdminRepository,
    IInvestmentRepository, IReportRepository, IAiLogRepository
{
    private readonly Lock _gate = new();

    private readonly List<User> _users = [];
    private readonly List<Client> _clients = [];
    private readonly Dictionary<int, ClientOnboarding> _onboarding = [];
    private readonly Dictionary<int, int?> _verifiedBy = [], _readyBy = [];
    private readonly List<ClientHolder> _holders = [];
    private readonly Dictionary<int, ClientPersonalDetails> _personal = [];
    private readonly Dictionary<int, ClientNriDetails> _nri = [];
    private readonly List<Nominee> _nominees = [];
    private readonly Dictionary<int, BankDetails> _banks = [];
    private readonly List<(ClientDocument Doc, byte[] Content)> _documents = [];
    private readonly Dictionary<(int ClientId, string Section), (SectionReview Review, int? ReviewedBy)> _sections = [];
    private readonly List<(VerificationEvent Event, int ActorUserId)> _history = [];
    private readonly List<(AssistanceEntry Entry, int AdminUserId)> _assistance = [];
    private readonly List<AdminActivity> _activity = [];
    private readonly List<MutualFundScheme> _schemes = [];
    private readonly Dictionary<int, SortedList<DateTime, decimal>> _nav = [];
    private readonly Dictionary<(int ClientId, int SchemeId), (decimal Units, decimal Invested, DateTime UpdatedAt)> _holdings = [];
    private readonly List<Transaction> _transactions = [];
    private readonly List<SipPlan> _sipPlans = [];
    private readonly List<Goal> _goals = [];
    private readonly List<AiLogEntry> _aiLogs = [];
    private int _nextUcc = 100001, _nextId = 1;

    private int NextId() => _nextId++;

    // ======================= users =======================

    /// <summary>Adds an admin login. Used by <see cref="DemoSeeder"/> and tests; there is no admin sign-up page.</summary>
    public int AddAdmin(string fullName, string email, string mobile, string passwordHash, DateTime createdAt)
    {
        lock (_gate)
        {
            if (_users.Any(u => u.Email == Normalise(email))) throw new DuplicateValueException("An account with this email already exists.");
            var user = new User { UserId = NextId(), RoleName = Roles.Admin, FullName = fullName, Email = Normalise(email), Mobile = mobile, PasswordHash = passwordHash, CreatedAt = createdAt };
            _users.Add(user);
            return user.UserId;
        }
    }

    public Task<User?> GetByEmailAsync(string email, CancellationToken ct = default)
    {
        lock (_gate) return Task.FromResult(Copy(_users.FirstOrDefault(u => u.Email == Normalise(email))));
    }

    public Task<User?> GetByIdAsync(int userId, CancellationToken ct = default)
    {
        lock (_gate) return Task.FromResult(Copy(_users.FirstOrDefault(u => u.UserId == userId)));
    }

    public Task<(int UserId, int ClientId)> RegisterClientAsync(NewClientRegistration r, CancellationToken ct = default)
    {
        lock (_gate)
        {
            if (_users.Any(u => u.Email == Normalise(r.Email))) throw new DuplicateValueException("An account with this email already exists. Sign in instead.");
            var user = new User { UserId = NextId(), RoleName = Roles.Client, FullName = r.FullName, Email = Normalise(r.Email), Mobile = r.Mobile, PasswordHash = r.PasswordHash, CreatedAt = r.CreatedAt };
            _users.Add(user);
            var client = new Client { ClientId = NextId(), UserId = user.UserId, DemoUcc = $"AIW{_nextUcc++}", CreatedAt = r.CreatedAt };
            _clients.Add(client);
            _onboarding[client.ClientId] = new ClientOnboarding { ClientId = client.ClientId, Status = OnboardingStatuses.NotStarted, CurrentStep = 2, UpdatedAt = r.CreatedAt };
            foreach (var s in Sections.All)
            {
                var review = new SectionReview
                {
                    SectionCode = s,
                    ReviewStatus = s is Sections.JointHolders or Sections.Nri or Sections.Guardian ? ReviewStatuses.NotApplicable : ReviewStatuses.PendingReview,
                };
                if (s == Sections.Registration) { review.LastEditedByRole = EditorRoles.Client; review.LastEditedAt = r.CreatedAt; }
                _sections[(client.ClientId, s)] = (review, null);
            }
            return Task.FromResult((user.UserId, client.ClientId));
        }
    }

    public Task RecordSuccessfulLoginAsync(int userId, DateTime at, CancellationToken ct = default)
    {
        lock (_gate)
        {
            if (_users.FirstOrDefault(u => u.UserId == userId) is { } u) { u.LastLoginAt = at; u.FailedLoginCount = 0; u.LockoutEndsAt = null; }
        }
        return Task.CompletedTask;
    }

    public Task RecordFailedLoginAsync(int userId, DateTime? lockoutEndsAt, CancellationToken ct = default)
    {
        lock (_gate)
        {
            if (_users.FirstOrDefault(u => u.UserId == userId) is { } u)
            {
                u.FailedLoginCount = lockoutEndsAt is null ? u.FailedLoginCount + 1 : 0;
                u.LockoutEndsAt = lockoutEndsAt;
            }
        }
        return Task.CompletedTask;
    }

    public Task UpdatePasswordHashAsync(int userId, string passwordHash, CancellationToken ct = default)
    {
        lock (_gate) { if (_users.FirstOrDefault(u => u.UserId == userId) is { } u) u.PasswordHash = passwordHash; }
        return Task.CompletedTask;
    }

    /// <summary>Tests use this to disable an account.</summary>
    public void SetActive(int userId, bool active)
    {
        lock (_gate) { if (_users.FirstOrDefault(u => u.UserId == userId) is { } u) u.IsActive = active; }
    }

    // ======================= client profile =======================

    public Task<int?> GetClientIdForUserAsync(int userId, CancellationToken ct = default)
    {
        lock (_gate) return Task.FromResult(_clients.FirstOrDefault(c => c.UserId == userId)?.ClientId);
    }

    public Task<ClientProfile?> GetProfileAsync(int clientId, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var client = _clients.FirstOrDefault(c => c.ClientId == clientId);
            if (client is null) return Task.FromResult<ClientProfile?>(null);
            var user = _users.First(u => u.UserId == client.UserId);
            var c = Copy(client)!;
            c.FullName = user.FullName; c.Email = user.Email; c.Mobile = user.Mobile; c.IsActive = user.IsActive;

            var onboarding = Copy(_onboarding[clientId])!;
            onboarding.VerifiedBy = NameOf(_verifiedBy.GetValueOrDefault(clientId));
            onboarding.InvestmentReadyBy = NameOf(_readyBy.GetValueOrDefault(clientId));

            var profile = new ClientProfile
            {
                Client = c,
                Onboarding = onboarding,
                Holders = _holders.Where(h => h.ClientId == clientId).Select(h => Copy(h)!).ToList(),
                Personal = Copy(_personal.GetValueOrDefault(clientId)),
                Nri = Copy(_nri.GetValueOrDefault(clientId)),
                Nominees = _nominees.Where(n => n.ClientId == clientId).OrderBy(n => n.NomineeId).Select(n => Copy(n)!).ToList(),
                Bank = Copy(_banks.GetValueOrDefault(clientId)),
                Documents = _documents.Where(d => d.Doc.ClientId == clientId && d.Doc.IsCurrent).Select(d => Copy(d.Doc)!).ToList(),
            };
            foreach (var ((cid, code), (review, reviewedBy)) in _sections)
            {
                if (cid != clientId) continue;
                var r = Copy(review)!;
                r.ReviewedBy = NameOf(reviewedBy);
                profile.Sections[code] = r;
            }
            return Task.FromResult<ClientProfile?>(profile);
        }
    }

    public Task SaveRegistrationAsync(int clientId, string fullName, string mobile, SectionEdit edit, CancellationToken ct = default) =>
        Edit(clientId, Sections.Registration, edit, () =>
        {
            var user = _users.First(u => u.UserId == ClientOrThrow(clientId).UserId);
            user.FullName = fullName; user.Mobile = mobile;
        });

    public Task SaveKycAsync(int clientId, KycUpdate kyc, SectionEdit edit, CancellationToken ct = default) =>
        Edit(clientId, Sections.Kyc, edit, () =>
        {
            UpsertHolder(clientId, kyc.Primary, edit);   // first: it is the step that can fail (duplicate PAN)
            var client = ClientOrThrow(clientId);
            client.ClientType = kyc.ClientType;
            client.HoldingMode = kyc.HoldingMode;
            foreach (var (section, applies) in kyc.SectionApplies)
            {
                var (review, by) = _sections[(clientId, section)];
                review.ReviewStatus = !applies ? ReviewStatuses.NotApplicable
                    : review.ReviewStatus == ReviewStatuses.NotApplicable ? ReviewStatuses.PendingReview : review.ReviewStatus;
                _sections[(clientId, section)] = (review, by);
            }
            if (!kyc.SectionApplies.GetValueOrDefault(Sections.JointHolders)) _holders.RemoveAll(h => h.ClientId == clientId && h.HolderRole is HolderRoles.Second or HolderRoles.Third);
            if (!kyc.SectionApplies.GetValueOrDefault(Sections.Guardian)) _holders.RemoveAll(h => h.ClientId == clientId && h.HolderRole == HolderRoles.Guardian);
            if (!kyc.SectionApplies.GetValueOrDefault(Sections.Nri)) _nri.Remove(clientId);
            if (!kyc.SectionApplies.GetValueOrDefault(Sections.Nominees, true))
            {
                _nominees.RemoveAll(n => n.ClientId == clientId);
                _onboarding[clientId].NomineeDecision = null;
            }
        });

    public Task SavePersonalAsync(int clientId, ClientPersonalDetails details, SectionEdit edit, CancellationToken ct = default) =>
        Edit(clientId, Sections.Personal, edit, () =>
        {
            var d = Copy(details)!;
            d.ClientId = clientId; d.EnteredByRole = edit.Role; d.UpdatedAt = edit.At;
            _personal[clientId] = d;
        });

    public Task SaveHolderAsync(int clientId, ClientHolder holder, SectionEdit edit, CancellationToken ct = default) =>
        Edit(clientId, holder.HolderRole == HolderRoles.Guardian ? Sections.Guardian : Sections.JointHolders, edit, () => UpsertHolder(clientId, holder, edit));

    public Task RemoveHolderAsync(int clientId, string holderRole, SectionEdit edit, CancellationToken ct = default) =>
        Edit(clientId, holderRole == HolderRoles.Guardian ? Sections.Guardian : Sections.JointHolders, edit, () =>
        {
            _holders.RemoveAll(h => h.ClientId == clientId && h.HolderRole == holderRole);
            if (holderRole == HolderRoles.Second && _holders.FirstOrDefault(h => h.ClientId == clientId && h.HolderRole == HolderRoles.Third) is { } third)
                third.HolderRole = HolderRoles.Second;
        });

    public Task SaveNriAsync(int clientId, ClientNriDetails details, SectionEdit edit, CancellationToken ct = default) =>
        Edit(clientId, Sections.Nri, edit, () =>
        {
            if (details.CountryOfResidence.Trim().Equals("India", StringComparison.OrdinalIgnoreCase))
                throw new BusinessRuleException("The country of residence must be outside India for an NRE/NRO account.");
            var d = Copy(details)!;
            d.ClientId = clientId; d.EnteredByRole = edit.Role; d.UpdatedAt = edit.At;
            _nri[clientId] = d;
        });

    public async Task<int> SaveNomineeAsync(int clientId, Nominee nominee, SectionEdit edit, CancellationToken ct = default)
    {
        var id = nominee.NomineeId;
        await Edit(clientId, Sections.Nominees, edit, () =>
        {
            var n = Copy(nominee)!;
            n.ClientId = clientId; n.EnteredByRole = edit.Role; n.UpdatedAt = edit.At;
            if (n.NomineeId == 0)
            {
                n.NomineeId = NextId();
                _nominees.Add(n);
                _onboarding[clientId].NomineeDecision = NomineeDecisions.Nominate;
            }
            else
            {
                var i = _nominees.FindIndex(x => x.NomineeId == n.NomineeId && x.ClientId == clientId);
                if (i < 0) throw new BusinessRuleException("That nominee was not found.");
                _nominees[i] = n;
            }
            id = n.NomineeId;
        });
        return id;
    }

    public Task RemoveNomineeAsync(int clientId, int nomineeId, SectionEdit edit, CancellationToken ct = default) =>
        Edit(clientId, Sections.Nominees, edit, () => _nominees.RemoveAll(n => n.NomineeId == nomineeId && n.ClientId == clientId));

    public Task SetNomineeDecisionAsync(int clientId, string decision, SectionEdit edit, CancellationToken ct = default) =>
        Edit(clientId, Sections.Nominees, edit, () =>
        {
            _onboarding[clientId].NomineeDecision = decision;
            if (decision == NomineeDecisions.OptOut) _nominees.RemoveAll(n => n.ClientId == clientId);
        });

    public Task SaveBankAsync(int clientId, BankDetails bank, SectionEdit edit, CancellationToken ct = default) =>
        Edit(clientId, Sections.Bank, edit, () =>
        {
            var b = Copy(bank)!;
            b.ClientId = clientId; b.EnteredByRole = edit.Role; b.UpdatedAt = edit.At;
            b.BankDetailsId = _banks.TryGetValue(clientId, out var old) ? old.BankDetailsId : NextId();
            _banks[clientId] = b;
        });

    public async Task<int> AddDocumentAsync(int clientId, NewDocument document, SectionEdit edit, CancellationToken ct = default)
    {
        var id = 0;
        await Edit(clientId, Sections.Documents, edit, () =>
        {
            foreach (var (doc, _) in _documents.Where(d => d.Doc.ClientId == clientId && d.Doc.DocumentType == document.DocumentType && d.Doc.IsCurrent))
                doc.IsCurrent = false;
            var added = new ClientDocument
            {
                DocumentId = NextId(), ClientId = clientId, DocumentType = document.DocumentType, OriginalFileName = document.OriginalFileName,
                ContentType = document.ContentType, SizeBytes = document.Content.Length, UploadedByRole = edit.Role, UploadedAt = edit.At,
            };
            _documents.Add((added, document.Content.ToArray()));
            id = added.DocumentId;
        });
        return id;
    }

    public Task<DocumentFile?> GetDocumentFileAsync(int clientId, int documentId, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var match = _documents.FirstOrDefault(d => d.Doc.DocumentId == documentId && d.Doc.ClientId == clientId);
            return Task.FromResult(match.Doc is null ? null : new DocumentFile(match.Doc.OriginalFileName, match.Doc.ContentType, match.Content.ToArray()));
        }
    }

    public Task SaveRiskProfileAsync(int clientId, string riskProfile, int riskScore, DateTime at, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var c = ClientOrThrow(clientId);
            c.RiskProfile = riskProfile; c.RiskScore = riskScore; c.RiskProfiledAt = at;
        }
        return Task.CompletedTask;
    }

    // ======================= onboarding workflow =======================

    public Task ChangeStatusAsync(StatusChange change, CancellationToken ct = default)
    {
        lock (_gate) ApplyStatusChange(change);
        return Task.CompletedTask;
    }

    public Task SetCurrentStepAsync(int clientId, int step, CancellationToken ct = default)
    {
        lock (_gate) { var o = _onboarding[clientId]; if (o.CurrentStep < step) o.CurrentStep = step; }
        return Task.CompletedTask;
    }

    public Task ReviewSectionAsync(SectionReviewUpdate u, CancellationToken ct = default)
    {
        lock (_gate)
        {
            if (u.StatusChange is { } change) ApplyStatusChange(change);
            var (review, _) = _sections[(u.ClientId, u.SectionCode)];
            review.ReviewStatus = u.ReviewStatus; review.ReviewRemarks = u.Remarks; review.ReviewedAt = u.At;
            _sections[(u.ClientId, u.SectionCode)] = (review, u.AdminUserId);
            AddHistory(u.ClientId, HistoryEvents.SectionReviewed, u.SectionCode, null, u.ReviewStatus, u.Remarks, u.AdminUserId, EditorRoles.Admin, u.At);
        }
        return Task.CompletedTask;
    }

    public Task ReviewDocumentAsync(DocumentReviewUpdate u, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var doc = _documents.Select(d => d.Doc).FirstOrDefault(d => d.DocumentId == u.DocumentId && d.ClientId == u.ClientId && d.IsCurrent)
                ?? throw new BusinessRuleException("That document was not found or has been replaced.");
            doc.ReviewStatus = u.ReviewStatus; doc.ReviewRemarks = u.Remarks; doc.ReviewedAt = u.At;
            var remarks = DocumentTypes.Label(doc.DocumentType) + (string.IsNullOrWhiteSpace(u.Remarks) ? "" : ": " + u.Remarks);
            AddHistory(u.ClientId, HistoryEvents.DocumentReviewed, Sections.Documents, null, u.ReviewStatus, remarks, u.AdminUserId, EditorRoles.Admin, u.At);
        }
        return Task.CompletedTask;
    }

    public Task<List<VerificationEvent>> GetHistoryAsync(int clientId, CancellationToken ct = default)
    {
        lock (_gate)
        {
            return Task.FromResult(_history.Where(h => h.Event.ClientId == clientId)
                .OrderByDescending(h => h.Event.CreatedAt).ThenByDescending(h => h.Event.HistoryId)
                .Select(h => { var e = Copy(h.Event)!; e.ActorName = NameOf(h.ActorUserId) ?? ""; return e; }).ToList());
        }
    }

    public Task<List<AssistanceEntry>> GetAssistanceAsync(int clientId, CancellationToken ct = default)
    {
        lock (_gate)
        {
            return Task.FromResult(_assistance.Where(a => a.Entry.ClientId == clientId)
                .OrderByDescending(a => a.Entry.CreatedAt).ThenBy(a => a.Entry.AssistanceId)
                .Select(a => { var e = Copy(a.Entry)!; e.AdminName = NameOf(a.AdminUserId) ?? ""; return e; }).ToList());
        }
    }

    public Task RespondToAssistanceAsync(AssistanceResponse a, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var pending = _assistance.Select(x => x.Entry)
                .Where(e => e.BatchId == a.BatchId && e.ClientId == a.ClientId && e.RequiresClientConfirmation && e.ClientResponse is null).ToList();
            if (pending.Count == 0) throw new BusinessRuleException("There is nothing waiting for your confirmation.");
            foreach (var e in pending) { e.ClientResponse = a.Confirmed ? "Confirmed" : "Disputed"; e.ClientComment = a.Comment; e.ClientRespondedAt = a.At; }
            var section = pending[0].SectionCode;
            var (review, by) = _sections[(a.ClientId, section)];
            review.AwaitingClientConfirmation = _assistance.Any(x => x.Entry.ClientId == a.ClientId && x.Entry.SectionCode == section
                && x.Entry.RequiresClientConfirmation && x.Entry.ClientResponse is null);
            if (!a.Confirmed)
            {
                review.ReviewStatus = ReviewStatuses.ChangesRequired;
                review.ReviewRemarks = WorkflowSql.Truncate("The client disputed a change made by operations: " + (a.Comment ?? "no comment"), 500);
            }
            _sections[(a.ClientId, section)] = (review, by);
            AddHistory(a.ClientId, a.Confirmed ? HistoryEvents.ClientConfirmed : HistoryEvents.ClientDisputed, section, null, null, a.Comment, a.UserId, EditorRoles.Client, a.At);
        }
        return Task.CompletedTask;
    }

    // ======================= admin =======================

    public Task<SearchPage<ClientSearchRow>> SearchClientsAsync(ClientSearchCriteria c, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var text = string.IsNullOrWhiteSpace(c.SearchText) ? null : c.SearchText.Trim();
            bool Has(string? value) => value is not null && text is not null && value.Contains(text, StringComparison.OrdinalIgnoreCase);

            var rows = _clients.Select(client =>
            {
                var user = _users.First(u => u.UserId == client.UserId);
                var o = _onboarding[client.ClientId];
                var sections = _sections.Where(s => s.Key.ClientId == client.ClientId).Select(s => s.Value.Review.ReviewStatus).ToList();
                return new ClientSearchRow
                {
                    ClientId = client.ClientId, DemoUcc = client.DemoUcc, FullName = user.FullName, Email = user.Email, Mobile = user.Mobile,
                    ClientType = client.ClientType, CreatedAt = client.CreatedAt, Status = o.Status, CurrentStep = o.CurrentStep, SubmittedAt = o.SubmittedAt,
                    PrimaryPan = _holders.FirstOrDefault(h => h.ClientId == client.ClientId && h.HolderRole == HolderRoles.Primary)?.PanDemo,
                    SectionsVerified = sections.Count(s => s == ReviewStatuses.Verified),
                    SectionsApplicable = sections.Count(s => s != ReviewStatuses.NotApplicable),
                    SectionsNeedingChanges = sections.Count(s => s == ReviewStatuses.ChangesRequired),
                    IsInvestmentReady = o.Status == OnboardingStatuses.InvestmentReady,
                };
            })
            .Where(r => text is null || Has(r.FullName) || Has(r.Email) || Has(r.Mobile) || Has(r.DemoUcc)
                || _holders.Any(h => h.ClientId == r.ClientId && (h.PanDemo == text.ToUpperInvariant() || Has(h.FullName))))
            .Where(r => string.IsNullOrWhiteSpace(c.ClientType) || r.ClientType == c.ClientType)
            .Where(r => string.IsNullOrWhiteSpace(c.Status) || r.Status == c.Status
                || (c.Status == ClientSearchCriteria.AwaitingReview && r.Status is OnboardingStatuses.SubmittedForVerification or OnboardingStatuses.VerificationInProgress))
            .Where(r => (c.CreatedFrom is null || r.CreatedAt >= c.CreatedFrom) && (c.CreatedBefore is null || r.CreatedAt < c.CreatedBefore))
            .ToList();

            Func<ClientSearchRow, object?> key = c.SortColumn switch
            {
                "name" => r => r.FullName,
                "ucc" => r => r.DemoUcc,
                "type" => r => r.ClientType,
                "status" => r => r.Status,
                _ => r => r.CreatedAt,
            };
            var sorted = (c.SortDescending ? rows.OrderByDescending(key) : rows.OrderBy(key)).ThenByDescending(r => r.ClientId).ToList();
            var size = c.PageSize is >= 1 and <= 100 ? c.PageSize : 20;
            var page = Math.Max(1, c.PageNumber);
            return Task.FromResult(new SearchPage<ClientSearchRow>(sorted.Skip((page - 1) * size).Take(size).ToList(), sorted.Count, page, size));
        }
    }

    public Task<DashboardCounts> GetDashboardCountsAsync(CancellationToken ct = default)
    {
        lock (_gate)
        {
            var s = _onboarding.Values.Select(o => o.Status).ToList();
            return Task.FromResult(new DashboardCounts
            {
                TotalClients = s.Count,
                AwaitingVerification = s.Count(x => x is OnboardingStatuses.SubmittedForVerification or OnboardingStatuses.VerificationInProgress),
                IncompleteOnboarding = s.Count(x => x is OnboardingStatuses.NotStarted or OnboardingStatuses.InProgress),
                ChangesRequested = s.Count(x => x == OnboardingStatuses.ChangesRequested),
                Verified = s.Count(x => x == OnboardingStatuses.Verified),
                InvestmentReady = s.Count(x => x == OnboardingStatuses.InvestmentReady),
                Rejected = s.Count(x => x == OnboardingStatuses.Rejected),
            });
        }
    }

    public Task AddActivityAsync(AdminActivity activity, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var a = Copy(activity)!;
            a.ActivityId = NextId();
            a.Details = WorkflowSql.Truncate(a.Details, 1000);
            _activity.Add(a);
        }
        return Task.CompletedTask;
    }

    public Task<SearchPage<ActivityRecord>> GetActivityFeedAsync(ActivityFilter filter, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var feed = _history.Select(h => new ActivityRecord
                {
                    Source = "history", Id = h.Event.HistoryId, CreatedAt = h.Event.CreatedAt, ClientId = h.Event.ClientId, EventType = h.Event.EventType,
                    SectionCode = h.Event.SectionCode, FromStatus = h.Event.FromStatus, ToStatus = h.Event.ToStatus, Remarks = h.Event.Remarks,
                    ActorName = NameOf(h.ActorUserId) ?? "", ActorRole = h.Event.ActorRole,
                })
                .Concat(_activity.Select(a => new ActivityRecord
                {
                    Source = "admin", Id = a.ActivityId, CreatedAt = a.CreatedAt, ClientId = a.ClientId, EventType = a.Action, Remarks = a.Details,
                    ActorName = NameOf(a.AdminUserId) ?? "", ActorRole = EditorRoles.Admin,
                }))
                .Where(r => (filter.ClientId is null || r.ClientId == filter.ClientId)
                            && (filter.From is null || r.CreatedAt >= filter.From)
                            && (filter.To is null || r.CreatedAt < filter.To)
                            && (filter.Types is not { } types || types.Contains(r.EventType)))
                .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
                .ToList();
            var page = feed.Skip((Math.Max(1, filter.PageNumber) - 1) * filter.PageSize).Take(filter.PageSize).ToList();
            foreach (var r in page)
            {
                var client = _clients.FirstOrDefault(c => c.ClientId == r.ClientId);
                r.ClientName = NameOf(client?.UserId);
                r.ClientUcc = client?.DemoUcc;
            }
            return Task.FromResult(new SearchPage<ActivityRecord>(page, feed.Count, Math.Max(1, filter.PageNumber), filter.PageSize));
        }
    }

    public Task<List<AdminActivity>> GetActivityAsync(int clientId, int take = 50, CancellationToken ct = default)
    {
        lock (_gate)
        {
            return Task.FromResult(_activity.Where(a => a.ClientId == clientId).OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.ActivityId).Take(take)
                .Select(a => { var x = Copy(a)!; x.AdminName = NameOf(a.AdminUserId) ?? ""; return x; }).ToList());
        }
    }

    // ======================= investments =======================

    /// <summary>Adds a scheme with its NAV series up to <paramref name="navUntil"/>. Used by <see cref="DemoSeeder"/>.</summary>
    public int AddScheme(MutualFundScheme scheme, DateTime navUntil)
    {
        lock (_gate)
        {
            var s = Copy(scheme)!;
            s.SchemeId = _schemes.Count + 1;
            _schemes.Add(s);
            _nav[s.SchemeId] = new SortedList<DateTime, decimal>(NavGenerator.Series(s, navUntil).ToDictionary(p => p.NavDate, p => p.Nav));
            return s.SchemeId;
        }
    }

    public Task<List<MutualFundScheme>> GetSchemesAsync(bool activeOnly = true, CancellationToken ct = default)
    {
        lock (_gate)
        {
            return Task.FromResult(_schemes.Where(s => !activeOnly || s.IsActive)
                .OrderBy(s => s.AssetClass).ThenBy(s => s.Category).ThenBy(s => s.SchemeName).Select(WithLatestNav).ToList());
        }
    }

    public Task<MutualFundScheme?> GetSchemeAsync(int schemeId, CancellationToken ct = default)
    {
        lock (_gate) return Task.FromResult(_schemes.FirstOrDefault(s => s.SchemeId == schemeId) is { } s ? WithLatestNav(s) : null);
    }

    public Task<List<NavPoint>> GetNavHistoryAsync(int schemeId, DateTime from, DateTime to, CancellationToken ct = default)
    {
        lock (_gate)
        {
            if (!_nav.TryGetValue(schemeId, out var series)) return Task.FromResult(new List<NavPoint>());
            return Task.FromResult(series.Where(p => p.Key >= from.Date && p.Key <= to.Date).Select(p => new NavPoint(schemeId, p.Key, p.Value)).ToList());
        }
    }

    public Task<Dictionary<int, DateTime>> GetLatestNavDatesAsync(CancellationToken ct = default)
    {
        lock (_gate) return Task.FromResult(_nav.Where(n => n.Value.Count > 0).ToDictionary(n => n.Key, n => n.Value.Keys[^1]));
    }

    public Task AddNavPointsAsync(IReadOnlyList<NavPoint> points, CancellationToken ct = default)
    {
        lock (_gate)
        {
            foreach (var p in points)
            {
                if (!_nav.TryGetValue(p.SchemeId, out var series)) _nav[p.SchemeId] = series = [];
                if (!series.TryAdd(p.NavDate.Date, p.Nav)) throw new DuplicateValueException("A NAV for that scheme and date already exists.");
            }
        }
        return Task.CompletedTask;
    }

    public Task<List<PortfolioHolding>> GetHoldingsAsync(int clientId, CancellationToken ct = default)
    {
        lock (_gate)
        {
            return Task.FromResult(_holdings.Where(h => h.Key.ClientId == clientId && h.Value.Units > 0).Select(h =>
            {
                var scheme = _schemes.First(s => s.SchemeId == h.Key.SchemeId);
                var (navDate, nav) = LatestNav(scheme.SchemeId, DateTime.MaxValue);
                return new PortfolioHolding
                {
                    ClientId = clientId, SchemeId = scheme.SchemeId, Units = h.Value.Units, InvestedAmount = h.Value.Invested, UpdatedAt = h.Value.UpdatedAt,
                    RealizedGain = _transactions.Where(t => t.ClientId == clientId && t.SchemeId == scheme.SchemeId).Sum(t => t.RealizedGain ?? 0),
                    SchemeName = scheme.SchemeName, InstrumentType = scheme.InstrumentType, Category = scheme.Category, AssetClass = scheme.AssetClass, RiskLevel = scheme.RiskLevel,
                    Nav = nav, NavDate = navDate,
                };
            }).OrderByDescending(h => h.CurrentValue).ToList());
        }
    }

    public Task<List<Transaction>> GetTransactionsAsync(TransactionFilter f, CancellationToken ct = default)
    {
        lock (_gate) return Task.FromResult(FilterTransactions(f).Select(t => Copy(t)!).ToList());
    }

    public Task<TradeResult> ExecuteTradeAsync(TradeRequest q, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var scheme = _schemes.FirstOrDefault(s => s.SchemeId == q.SchemeId && s.IsActive)
                ?? throw new BusinessRuleException("This scheme has no NAV for that date or is closed.");
            var (navDate, nav) = LatestNav(scheme.SchemeId, q.At.Date);
            if (nav == 0) throw new BusinessRuleException("This scheme has no NAV for that date or is closed.");

            var held = _holdings.GetValueOrDefault((q.ClientId, q.SchemeId));
            var outcome = q.TransactionType == TransactionTypes.Redemption
                ? TradeMath.Redeem(held.Units, held.Invested, q.Amount, nav, q.RedeemAll)
                : TradeMath.Buy(held.Units, held.Invested, q.Amount, nav);

            SipPlan? plan = null;
            if (q.SipPlanId is { } planId)
            {
                plan = _sipPlans.FirstOrDefault(p => p.SipPlanId == planId && p.ClientId == q.ClientId && p.Status == SipStatuses.Active && p.NextInstalmentDate == q.At.Date)
                    ?? throw new ConcurrencyException("This SIP instalment has already been processed.");
            }

            // Nothing has changed yet, so a failure above leaves the store exactly as it was, as a rolled-back transaction would.
            _holdings[(q.ClientId, q.SchemeId)] = (outcome.NewUnits, outcome.NewInvested, q.At);
            var t = new Transaction
            {
                TransactionId = NextId(), ClientId = q.ClientId, SchemeId = q.SchemeId, TransactionType = q.TransactionType, Amount = outcome.Amount,
                Units = outcome.Units, Nav = nav, NavDate = navDate, CostOfUnitsSold = outcome.CostOfUnitsSold, RealizedGain = outcome.RealizedGain,
                SipPlanId = q.SipPlanId, TransactionDate = q.At, SchemeName = scheme.SchemeName, AssetClass = scheme.AssetClass,
            };
            _transactions.Add(t);
            if (plan is not null) plan.NextInstalmentDate = plan.NextInstalmentDate.AddMonths(1);
            return Task.FromResult(new TradeResult(t.TransactionId, t.Units, nav, navDate, t.Amount, t.RealizedGain));
        }
    }

    public Task<List<SipPlan>> GetSipPlansAsync(int clientId, CancellationToken ct = default)
    {
        lock (_gate) return Task.FromResult(_sipPlans.Where(p => p.ClientId == clientId).OrderBy(p => p.NextInstalmentDate).ThenBy(p => p.SipPlanId).Select(PlanWithTotals).ToList());
    }

    public Task<List<SipPlan>> GetDueSipPlansAsync(int? clientId, DateTime asOf, CancellationToken ct = default)
    {
        lock (_gate)
        {
            return Task.FromResult(_sipPlans.Where(p => p.Status == SipStatuses.Active && p.NextInstalmentDate <= asOf.Date && (clientId is null || p.ClientId == clientId))
                .OrderBy(p => p.NextInstalmentDate).ThenBy(p => p.SipPlanId).Select(PlanWithTotals).ToList());
        }
    }

    public Task<int> CreateSipPlanAsync(SipPlan plan, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var p = Copy(plan)!;
            p.SipPlanId = NextId();
            p.NextInstalmentDate = p.StartDate.Date;
            p.Status = SipStatuses.Active;
            p.SchemeName = _schemes.First(s => s.SchemeId == p.SchemeId).SchemeName;
            _sipPlans.Add(p);
            return Task.FromResult(p.SipPlanId);
        }
    }

    public Task UpdateSipStatusAsync(int clientId, int sipPlanId, string status, DateTime at, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var p = _sipPlans.FirstOrDefault(x => x.SipPlanId == sipPlanId && x.ClientId == clientId && x.Status != SipStatuses.Cancelled)
                ?? throw new BusinessRuleException("That SIP was not found or is already cancelled.");
            p.Status = status;
        }
        return Task.CompletedTask;
    }

    public Task<List<Goal>> GetGoalsAsync(int clientId, CancellationToken ct = default)
    {
        lock (_gate) return Task.FromResult(_goals.Where(g => g.ClientId == clientId).OrderBy(g => g.TargetYear).ThenBy(g => g.GoalId).Select(g => Copy(g)!).ToList());
    }

    public Task<Goal?> GetGoalAsync(int clientId, int goalId, CancellationToken ct = default)
    {
        lock (_gate) return Task.FromResult(Copy(_goals.FirstOrDefault(g => g.ClientId == clientId && g.GoalId == goalId)));
    }

    public Task<int> SaveGoalAsync(Goal goal, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var g = Copy(goal)!;
            if (g.GoalId == 0) { g.GoalId = NextId(); _goals.Add(g); return Task.FromResult(g.GoalId); }
            var i = _goals.FindIndex(x => x.GoalId == g.GoalId && x.ClientId == g.ClientId);
            if (i < 0) throw new BusinessRuleException("Goal not found.");
            g.CreatedAt = _goals[i].CreatedAt;
            _goals[i] = g;
            return Task.FromResult(g.GoalId);
        }
    }

    public Task DeleteGoalAsync(int clientId, int goalId, CancellationToken ct = default)
    {
        lock (_gate) _goals.RemoveAll(g => g.ClientId == clientId && g.GoalId == goalId);
        return Task.CompletedTask;
    }

    // ======================= reports =======================

    public Task<List<AumByAssetClassRow>> GetAumByAssetClassAsync(CancellationToken ct = default)
    {
        lock (_gate)
        {
            return Task.FromResult(_holdings.Where(h => h.Value.Units > 0)
                .Select(h => (Scheme: _schemes.First(s => s.SchemeId == h.Key.SchemeId), h.Key.ClientId, h.Value.Units, h.Value.Invested))
                .GroupBy(x => x.Scheme.AssetClass)
                .Select(g => new AumByAssetClassRow
                {
                    AssetClass = g.Key,
                    Aum = Math.Round(g.Sum(x => x.Units * LatestNav(x.Scheme.SchemeId, DateTime.MaxValue).Nav), 2),
                    Invested = g.Sum(x => x.Invested),
                    Investors = g.Select(x => x.ClientId).Distinct().Count(),
                })
                .OrderByDescending(r => r.Aum).ToList());
        }
    }

    public Task<List<OnboardingFunnelRow>> GetOnboardingFunnelAsync(CancellationToken ct = default)
    {
        lock (_gate)
        {
            var o = _onboarding.Values.ToList();
            return Task.FromResult(new List<OnboardingFunnelRow>
            {
                new() { StageOrder = 1, Stage = "Registered", Clients = o.Count },
                new() { StageOrder = 2, Stage = "Started onboarding", Clients = o.Count(x => x.StartedAt is not null) },
                new() { StageOrder = 3, Stage = "Submitted", Clients = o.Count(x => x.SubmittedAt is not null) },
                new() { StageOrder = 4, Stage = "Verified", Clients = o.Count(x => x.VerifiedAt is not null) },
                new() { StageOrder = 5, Stage = "Investment ready", Clients = o.Count(x => x.Status == OnboardingStatuses.InvestmentReady) },
            });
        }
    }

    public Task<List<ClientsByTypeRow>> GetClientsByTypeAndStatusAsync(CancellationToken ct = default)
    {
        lock (_gate)
        {
            return Task.FromResult(_clients.GroupBy(c => (Type: c.ClientType ?? "NotChosen", _onboarding[c.ClientId].Status))
                .Select(g => new ClientsByTypeRow { ClientType = g.Key.Type, Status = g.Key.Status, Clients = g.Count() })
                .OrderBy(r => r.ClientType).ThenBy(r => r.Status).ToList());
        }
    }

    public Task<List<TopSchemeRow>> GetTopSchemesAsync(int top = 5, CancellationToken ct = default)
    {
        lock (_gate)
        {
            return Task.FromResult(_holdings.Where(h => h.Value.Units > 0)
                .GroupBy(h => h.Key.SchemeId)
                .Select(g =>
                {
                    var s = _schemes.First(x => x.SchemeId == g.Key);
                    return new TopSchemeRow
                    {
                        SchemeId = s.SchemeId, SchemeName = s.SchemeName, Category = s.Category, AssetClass = s.AssetClass,
                        Aum = Math.Round(g.Sum(h => h.Value.Units) * LatestNav(s.SchemeId, DateTime.MaxValue).Nav, 2),
                        Investors = g.Select(h => h.Key.ClientId).Distinct().Count(),
                    };
                })
                .OrderByDescending(r => r.Aum).Take(top).ToList());
        }
    }

    public Task<DataTable> GetTransactionsTableAsync(TransactionFilter f, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var table = new DataTable("Transactions");
            table.Columns.Add("Date", typeof(DateTime));
            table.Columns.Add("Scheme", typeof(string));
            table.Columns.Add("Type", typeof(string));
            table.Columns.Add("Amount (Rs)", typeof(decimal));
            table.Columns.Add("Units", typeof(decimal));
            table.Columns.Add("NAV", typeof(decimal));
            table.Columns.Add("NAV date", typeof(DateTime));
            table.Columns.Add("Realised gain (Rs)", typeof(decimal));
            foreach (var t in FilterTransactions(f with { Take = int.MaxValue }))
                table.Rows.Add(t.TransactionDate, t.SchemeName, t.TransactionType, t.Amount, t.Units, t.Nav, t.NavDate, (object?)t.RealizedGain ?? DBNull.Value);
            return Task.FromResult(table);
        }
    }

    // ======================= AI log =======================

    public Task AddAsync(AiLogEntry entry, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var e = Copy(entry)!;
            e.AiLogId = NextId();
            _aiLogs.Add(e);
        }
        return Task.CompletedTask;
    }

    public Task<List<AiLogEntry>> GetRecentAsync(int? clientId, int take = 20, CancellationToken ct = default)
    {
        lock (_gate)
        {
            return Task.FromResult(_aiLogs.Where(e => clientId is null || e.ClientId == clientId)
                .OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.AiLogId).Take(take).Select(e => Copy(e)!).ToList());
        }
    }

    // ======================= helpers (callers hold _gate) =======================

    /// <summary>The in-memory equivalent of a section save's transaction: validate, change, then bookkeeping.</summary>
    private Task Edit(int clientId, string section, SectionEdit edit, Action change)
    {
        lock (_gate)
        {
            ClientOrThrow(clientId);
            // Check the status move first: in SQL it runs inside the same transaction, so a stale status rolls back the edit too.
            if (edit.StatusChange is { } sc && _onboarding[clientId].Status != sc.From)
                throw new ConcurrencyException("This application changed while you were looking at it. Reload the page and try again.");
            change();

            var (review, by) = _sections[(clientId, section)];
            if (review.ReviewStatus != ReviewStatuses.NotApplicable) review.ReviewStatus = ReviewStatuses.PendingReview;
            review.ReviewRemarks = null;
            review.LastEditedByRole = edit.Role;
            review.LastEditedAt = edit.At;
            review.AwaitingClientConfirmation = edit.Role == EditorRoles.Client ? false
                : edit.Assistance?.RequiresClientConfirmation == true || review.AwaitingClientConfirmation;
            _sections[(clientId, section)] = (review, by);

            var onboarding = _onboarding[clientId];
            if (edit.ReachedStep is { } step && onboarding.CurrentStep < step) onboarding.CurrentStep = step;
            onboarding.UpdatedAt = edit.At;

            if (edit.Assistance is { } a)
            {
                foreach (var c in a.Changes)
                {
                    _assistance.Add((new AssistanceEntry
                    {
                        AssistanceId = NextId(), BatchId = a.BatchId, ClientId = clientId, SectionCode = section, FieldName = c.Field,
                        OldValue = WorkflowSql.Truncate(c.OldValue, 400), NewValue = WorkflowSql.Truncate(c.NewValue, 400), Reason = a.Reason,
                        RequiresClientConfirmation = a.RequiresClientConfirmation, CreatedAt = edit.At,
                    }, edit.UserId));
                }
                AddHistory(clientId, HistoryEvents.AssistedEdit, section, null, null, a.Reason, edit.UserId, EditorRoles.Admin, edit.At);
            }
            if (edit.StatusChange is { } change2) ApplyStatusChange(change2);
        }
        return Task.CompletedTask;
    }

    private void ApplyStatusChange(StatusChange s)
    {
        var o = _onboarding.GetValueOrDefault(s.ClientId);
        if (o is null || o.Status != s.From)
            throw new ConcurrencyException("This application changed while you were looking at it. Reload the page and try again.");
        o.Status = s.To;
        if (s.To == OnboardingStatuses.InProgress) o.StartedAt ??= s.At;
        if (s.To == OnboardingStatuses.SubmittedForVerification) o.SubmittedAt = s.At;
        if (s.To == OnboardingStatuses.Verified) { o.VerifiedAt = s.At; _verifiedBy[s.ClientId] = s.ActorUserId; }
        if (s.To is OnboardingStatuses.VerificationInProgress or OnboardingStatuses.ChangesRequested) { o.VerifiedAt = null; _verifiedBy.Remove(s.ClientId); }
        if (s.To == OnboardingStatuses.InvestmentReady) { o.InvestmentReadyAt = s.At; o.InvestmentReadyNotes = s.Remarks; _readyBy[s.ClientId] = s.ActorUserId; }
        if (s.From == OnboardingStatuses.InvestmentReady) { o.InvestmentReadyAt = null; o.InvestmentReadyNotes = null; _readyBy.Remove(s.ClientId); }
        if (s.To == OnboardingStatuses.Rejected) { o.RejectedAt = s.At; o.RejectionReason = s.Remarks; }
        o.UpdatedAt = s.At;
        AddHistory(s.ClientId, HistoryEvents.StatusChanged, null, s.From, s.To, s.Remarks, s.ActorUserId, s.ActorRole, s.At);
    }

    private void AddHistory(int clientId, string eventType, string? section, string? from, string? to, string? remarks, int actorUserId, string actorRole, DateTime at) =>
        _history.Add((new VerificationEvent
        {
            HistoryId = NextId(), ClientId = clientId, EventType = eventType, SectionCode = section, FromStatus = from, ToStatus = to,
            Remarks = WorkflowSql.Truncate(remarks, 500), ActorRole = actorRole, CreatedAt = at,
        }, actorUserId));

    private void UpsertHolder(int clientId, ClientHolder holder, SectionEdit edit)
    {
        var h = Copy(holder)!;
        h.ClientId = clientId; h.EnteredByRole = edit.Role; h.UpdatedAt = edit.At;
        if (h.HolderRole == HolderRoles.Primary && h.PanDemo is not null
            && _holders.Any(x => x.HolderRole == HolderRoles.Primary && x.PanDemo == h.PanDemo && x.ClientId != clientId))
            throw new DuplicateValueException("This PAN is already registered to another account.");
        var i = _holders.FindIndex(x => x.ClientId == clientId && x.HolderRole == h.HolderRole);
        if (i >= 0) { h.HolderId = _holders[i].HolderId; _holders[i] = h; }
        else { h.HolderId = NextId(); _holders.Add(h); }
    }

    private Client ClientOrThrow(int clientId) =>
        _clients.FirstOrDefault(c => c.ClientId == clientId) ?? throw new BusinessRuleException("Client not found.");

    private string? NameOf(int? userId) => userId is null ? null : _users.FirstOrDefault(u => u.UserId == userId)?.FullName;

    private (DateTime Date, decimal Nav) LatestNav(int schemeId, DateTime onOrBefore)
    {
        if (!_nav.TryGetValue(schemeId, out var series) || series.Count == 0) return (default, 0);
        // Binary search for the last date on or before the one asked for.
        var keys = series.Keys;
        int lo = 0, hi = keys.Count - 1, found = -1;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            if (keys[mid] <= onOrBefore) { found = mid; lo = mid + 1; } else hi = mid - 1;
        }
        return found < 0 ? (default, 0) : (keys[found], series.Values[found]);
    }

    private MutualFundScheme WithLatestNav(MutualFundScheme s)
    {
        var copy = Copy(s)!;
        var (date, nav) = LatestNav(s.SchemeId, DateTime.MaxValue);
        copy.Nav = nav == 0 ? s.StartNav : nav;
        copy.NavDate = nav == 0 ? NavGenerator.SeriesStart : date;
        return copy;
    }

    private SipPlan PlanWithTotals(SipPlan p)
    {
        var copy = Copy(p)!;
        var paid = _transactions.Where(t => t.SipPlanId == p.SipPlanId).ToList();
        copy.InstalmentsPaid = paid.Count;
        copy.TotalInvested = paid.Sum(t => t.Amount);
        return copy;
    }

    private IEnumerable<Transaction> FilterTransactions(TransactionFilter f) => _transactions
        .Where(t => t.ClientId == f.ClientId
            && (f.From is null || t.TransactionDate >= f.From.Value.Date)
            && (f.To is null || t.TransactionDate < f.To.Value.Date.AddDays(1))
            && (string.IsNullOrWhiteSpace(f.TransactionType) || t.TransactionType == f.TransactionType))
        .OrderByDescending(t => t.TransactionDate).ThenByDescending(t => t.TransactionId)
        .Take(f.Take);

    private static string Normalise(string email) => email.Trim().ToLowerInvariant();

    private static readonly MethodInfo CloneMethod = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)!;

    /// <summary>A shallow copy. The stored classes only hold values and strings, so a shallow copy is a full one.</summary>
    private static T? Copy<T>(T? item) where T : class => item is null ? null : (T)CloneMethod.Invoke(item, null)!;
}
