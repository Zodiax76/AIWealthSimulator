using System.Data;
using AIWealthSimulator.Models;

namespace AIWealthSimulator.Data;

// The repositories the services use. Each has two implementations:
//   - the SQL Server classes in this folder (UserRepository, ClientRepository, ...), written with plain ADO.NET;
//   - DemoDataStore, an in-memory copy used by the tests and by the exe when SQL Server isn't installed.
// Repositories store and load data, and make multi-step writes atomic. The business rules (who may do what, and
// when) live in Services/.

public interface IUserRepository
{
    Task<User?> GetByEmailAsync(string email, CancellationToken ct = default);
    Task<User?> GetByIdAsync(int userId, CancellationToken ct = default);
    /// <summary>Creates the login, the client account, its onboarding row and nine section rows in one transaction.</summary>
    /// <exception cref="DuplicateValueException">The email is already registered.</exception>
    Task<(int UserId, int ClientId)> RegisterClientAsync(NewClientRegistration registration, CancellationToken ct = default);
    Task RecordSuccessfulLoginAsync(int userId, DateTime at, CancellationToken ct = default);
    Task RecordFailedLoginAsync(int userId, DateTime? lockoutEndsAt, CancellationToken ct = default);
    Task UpdatePasswordHashAsync(int userId, string passwordHash, CancellationToken ct = default);
}

/// <summary>
/// One client's profile. Every Save method runs in one transaction that also marks the section for re-review, records
/// who edited it, writes the audit entries of an assisted edit and applies any status move in the <see cref="SectionEdit"/>.
/// </summary>
public interface IClientRepository
{
    Task<int?> GetClientIdForUserAsync(int userId, CancellationToken ct = default);
    Task<ClientProfile?> GetProfileAsync(int clientId, CancellationToken ct = default);

    Task SaveRegistrationAsync(int clientId, string fullName, string mobile, SectionEdit edit, CancellationToken ct = default);
    /// <summary>Also marks sections that no longer apply to the client type as not applicable, and deletes their data.</summary>
    Task SaveKycAsync(int clientId, KycUpdate kyc, SectionEdit edit, CancellationToken ct = default);
    Task SavePersonalAsync(int clientId, ClientPersonalDetails details, SectionEdit edit, CancellationToken ct = default);
    /// <summary>Adds or replaces a joint holder (Second, Third) or the guardian.</summary>
    Task SaveHolderAsync(int clientId, ClientHolder holder, SectionEdit edit, CancellationToken ct = default);
    Task RemoveHolderAsync(int clientId, string holderRole, SectionEdit edit, CancellationToken ct = default);
    Task SaveNriAsync(int clientId, ClientNriDetails details, SectionEdit edit, CancellationToken ct = default);
    Task<int> SaveNomineeAsync(int clientId, Nominee nominee, SectionEdit edit, CancellationToken ct = default);
    Task RemoveNomineeAsync(int clientId, int nomineeId, SectionEdit edit, CancellationToken ct = default);
    /// <summary>Opting out also removes any nominees.</summary>
    Task SetNomineeDecisionAsync(int clientId, string decision, SectionEdit edit, CancellationToken ct = default);
    Task SaveBankAsync(int clientId, BankDetails bank, SectionEdit edit, CancellationToken ct = default);
    /// <summary>Stores the file; a previous document of the same type is kept but no longer current.</summary>
    Task<int> AddDocumentAsync(int clientId, NewDocument document, SectionEdit edit, CancellationToken ct = default);
    Task<DocumentFile?> GetDocumentFileAsync(int clientId, int documentId, CancellationToken ct = default);
    Task SaveRiskProfileAsync(int clientId, string riskProfile, int riskScore, DateTime at, CancellationToken ct = default);
}

public interface IOnboardingRepository
{
    /// <exception cref="ConcurrencyException">The status is no longer <see cref="StatusChange.From"/>.</exception>
    Task ChangeStatusAsync(StatusChange change, CancellationToken ct = default);
    Task SetCurrentStepAsync(int clientId, int step, CancellationToken ct = default);
    Task ReviewSectionAsync(SectionReviewUpdate update, CancellationToken ct = default);
    Task ReviewDocumentAsync(DocumentReviewUpdate update, CancellationToken ct = default);
    Task<List<VerificationEvent>> GetHistoryAsync(int clientId, CancellationToken ct = default);
    Task<List<AssistanceEntry>> GetAssistanceAsync(int clientId, CancellationToken ct = default);
    /// <summary>A confirmation clears the section's "awaiting confirmation" flag; a dispute sends the section back for changes.</summary>
    Task RespondToAssistanceAsync(AssistanceResponse response, CancellationToken ct = default);
}

public interface IAdminRepository
{
    Task<SearchPage<ClientSearchRow>> SearchClientsAsync(ClientSearchCriteria criteria, CancellationToken ct = default);
    Task<DashboardCounts> GetDashboardCountsAsync(CancellationToken ct = default);
    Task AddActivityAsync(AdminActivity activity, CancellationToken ct = default);
    Task<List<AdminActivity>> GetActivityAsync(int clientId, int take = 50, CancellationToken ct = default);
    /// <summary>The activity log across all clients (or one), newest first, one page at a time.</summary>
    Task<SearchPage<ActivityRecord>> GetActivityFeedAsync(ActivityFilter filter, CancellationToken ct = default);
}

public interface IInvestmentRepository
{
    Task<List<MutualFundScheme>> GetSchemesAsync(bool activeOnly = true, CancellationToken ct = default);
    Task<MutualFundScheme?> GetSchemeAsync(int schemeId, CancellationToken ct = default);
    Task<List<NavPoint>> GetNavHistoryAsync(int schemeId, DateTime from, DateTime to, CancellationToken ct = default);
    /// <summary>The newest NAV date held for each scheme.</summary>
    Task<Dictionary<int, DateTime>> GetLatestNavDatesAsync(CancellationToken ct = default);
    Task AddNavPointsAsync(IReadOnlyList<NavPoint> points, CancellationToken ct = default);

    Task<List<PortfolioHolding>> GetHoldingsAsync(int clientId, CancellationToken ct = default);
    Task<List<Transaction>> GetTransactionsAsync(TransactionFilter filter, CancellationToken ct = default);
    /// <summary>Applies one simulated order at that day's NAV: ledger row and holding together, or neither.</summary>
    /// <exception cref="BusinessRuleException">For example, redeeming more than is held.</exception>
    Task<TradeResult> ExecuteTradeAsync(TradeRequest request, CancellationToken ct = default);

    Task<List<SipPlan>> GetSipPlansAsync(int clientId, CancellationToken ct = default);
    Task<int> CreateSipPlanAsync(SipPlan plan, CancellationToken ct = default);
    Task UpdateSipStatusAsync(int clientId, int sipPlanId, string status, DateTime at, CancellationToken ct = default);
    /// <summary>Active plans with an instalment due on or before <paramref name="asOf"/>, for one client or all.</summary>
    Task<List<SipPlan>> GetDueSipPlansAsync(int? clientId, DateTime asOf, CancellationToken ct = default);

    Task<List<Goal>> GetGoalsAsync(int clientId, CancellationToken ct = default);
    Task<Goal?> GetGoalAsync(int clientId, int goalId, CancellationToken ct = default);
    Task<int> SaveGoalAsync(Goal goal, CancellationToken ct = default);
    Task DeleteGoalAsync(int clientId, int goalId, CancellationToken ct = default);
}

public interface IReportRepository
{
    Task<List<AumByAssetClassRow>> GetAumByAssetClassAsync(CancellationToken ct = default);
    Task<List<OnboardingFunnelRow>> GetOnboardingFunnelAsync(CancellationToken ct = default);
    Task<List<ClientsByTypeRow>> GetClientsByTypeAndStatusAsync(CancellationToken ct = default);
    Task<List<TopSchemeRow>> GetTopSchemesAsync(int top = 5, CancellationToken ct = default);
    /// <summary>The client's transactions as a DataTable, filled by a SqlDataAdapter, for CSV export.</summary>
    Task<DataTable> GetTransactionsTableAsync(TransactionFilter filter, CancellationToken ct = default);
}

public interface IAiLogRepository
{
    Task AddAsync(AiLogEntry entry, CancellationToken ct = default);
    Task<List<AiLogEntry>> GetRecentAsync(int? clientId, int take = 20, CancellationToken ct = default);
}

/// <summary>The AI Laboratory's records (script 06): training runs and their losses, RAG evaluations, model versions.</summary>
public interface IAiLabRepository
{
    /// <summary>Creates or replaces a run and all its metrics (a run folder is re-imported while it is still training).</summary>
    Task UpsertTrainingRunAsync(TrainingRunRecord run, IReadOnlyList<TrainingMetricRecord> metrics, CancellationToken ct = default);
    Task<List<TrainingRunRecord>> GetTrainingRunsAsync(CancellationToken ct = default);
    Task<TrainingRunRecord?> GetTrainingRunAsync(string runId, CancellationToken ct = default);
    Task<List<TrainingMetricRecord>> GetTrainingMetricsAsync(string runId, CancellationToken ct = default);
    /// <summary>Adds an evaluation run unless one with the same dataset, model and creation time is already stored.</summary>
    Task<bool> AddRagEvalRunAsync(RagEvalRecord run, CancellationToken ct = default);
    Task<List<RagEvalRecord>> GetRagEvalRunsAsync(CancellationToken ct = default);
    /// <summary>Adds a model evaluation unless one for the same model, dataset and time is already stored.</summary>
    Task<bool> AddModelEvalRunAsync(ModelEvalRecord run, CancellationToken ct = default);
    Task<List<ModelEvalRecord>> GetModelEvalRunsAsync(CancellationToken ct = default);
    /// <summary>Creates or updates a model version by its unique name; returns its id.</summary>
    Task<int> UpsertModelVersionAsync(ModelVersionRecord model, CancellationToken ct = default);
    Task<List<ModelVersionRecord>> GetModelVersionsAsync(CancellationToken ct = default);
}

/// <summary>The AI pipeline's execution traces: one per request, with one stage per hook (script 06).</summary>
public interface IAiTraceRepository
{
    Task AddAsync(AiTrace trace, CancellationToken ct = default);
    Task<List<AiTrace>> GetRecentAsync(int take = 50, string? outcome = null, string? route = null, CancellationToken ct = default);
    Task<AiTrace?> GetAsync(Guid traceId, CancellationToken ct = default);
}

/// <summary>The RAG knowledge base: documents, their versions, chunks with embeddings, and ingestion runs.</summary>
public interface IKnowledgeRepository
{
    Task<KnowledgeDocument?> GetDocumentByKeyAsync(string docKey, CancellationToken ct = default);
    Task<List<KnowledgeDocument>> GetDocumentsAsync(CancellationToken ct = default);
    Task<List<KnowledgeDocumentVersion>> GetVersionsAsync(int documentId, CancellationToken ct = default);
    Task<List<KnowledgeChunk>> GetChunksAsync(int versionId, CancellationToken ct = default);

    /// <summary>Stores a new version of a document with its chunks and makes it current, atomically: the document row is
    /// created or updated, the previous version is marked Superseded and its chunks stop being current.</summary>
    Task<KnowledgeDocumentVersion> AddVersionAsync(KnowledgeDocument document, KnowledgeDocumentVersion version, IReadOnlyList<KnowledgeChunk> chunks, CancellationToken ct = default);
    /// <summary>Records a version whose ingestion failed (no chunks); the current version, if any, stays current.</summary>
    Task AddFailedVersionAsync(KnowledgeDocument document, KnowledgeDocumentVersion version, CancellationToken ct = default);
    /// <summary>The document's file has gone: it stops being searched, and its history is kept.</summary>
    Task DeactivateAsync(int documentId, CancellationToken ct = default);

    /// <summary>Current chunks of active documents, with their embeddings, for BM25 and MMR.</summary>
    Task<List<KnowledgeChunk>> GetCurrentChunksAsync(string? category = null, int? documentId = null, CancellationToken ct = default);
    /// <summary>Nearest current chunks to the query vector by cosine similarity (1 − cosine distance), best first.</summary>
    Task<List<(KnowledgeChunk Chunk, double Similarity)>> VectorSearchAsync(float[] query, string embeddingModel, int take, string? category = null, int? documentId = null, CancellationToken ct = default);
    /// <summary>Current chunks that have no embedding from this model yet (the model was down when they were ingested).</summary>
    Task<List<KnowledgeChunk>> GetChunksMissingEmbeddingAsync(string embeddingModel, CancellationToken ct = default);
    Task SetEmbeddingsAsync(string embeddingModel, IReadOnlyList<(long ChunkId, float[] Embedding)> embeddings, CancellationToken ct = default);

    Task<int> StartIngestionRunAsync(IngestionRun run, CancellationToken ct = default);
    Task FinishIngestionRunAsync(IngestionRun run, CancellationToken ct = default);
    Task<List<IngestionRun>> GetIngestionRunsAsync(int take = 20, CancellationToken ct = default);
}
