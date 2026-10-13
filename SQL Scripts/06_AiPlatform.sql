/* =====================================================================
   AIWealthSimulator - 06: AI platform tables (RAG, AI traces, evaluation, training, model versions)
   Rerunnable: every table is created only if it is missing, so this script never changes or deletes data,
   and it never touches the tables of scripts 02 to 04. The app runs it at start-up and in set-up.
   Needs SQL Server 2025 (the VECTOR type). Design: docs/ai-platform/02-STAGE2-DESIGN.md §6.
   ===================================================================== */
USE AIWealthSimulatorDB;
GO
SET QUOTED_IDENTIFIER ON;
GO

/* ---------- Knowledge base: documents, versions, chunks, ingestion runs ---------- */
IF OBJECT_ID('dbo.KnowledgeDocuments') IS NULL
CREATE TABLE dbo.KnowledgeDocuments
(
    DocumentId        INT IDENTITY(1,1) CONSTRAINT PK_KnowledgeDocuments PRIMARY KEY,
    DocKey            NVARCHAR(260)  NOT NULL CONSTRAINT UQ_KnowledgeDocuments_DocKey UNIQUE,
    Title             NVARCHAR(200)  NOT NULL,
    SourceType        VARCHAR(5)     NOT NULL CONSTRAINT CK_KnowledgeDocuments_Type CHECK (SourceType IN ('md', 'txt', 'html', 'pdf')),
    Category          NVARCHAR(40)   NULL,
    SourceUrl         NVARCHAR(400)  NULL,
    CurrentVersionId  INT            NULL,
    IsActive          BIT            NOT NULL CONSTRAINT DF_KnowledgeDocuments_Active DEFAULT (1),
    CreatedAt         DATETIME2(0)   NOT NULL CONSTRAINT DF_KnowledgeDocuments_Created DEFAULT (SYSUTCDATETIME()),
    UpdatedAt         DATETIME2(0)   NULL
);
GO
IF OBJECT_ID('dbo.KnowledgeDocumentVersions') IS NULL
CREATE TABLE dbo.KnowledgeDocumentVersions
(
    VersionId    INT IDENTITY(1,1) CONSTRAINT PK_KnowledgeDocumentVersions PRIMARY KEY,
    DocumentId   INT            NOT NULL CONSTRAINT FK_KnowledgeVersions_Documents REFERENCES dbo.KnowledgeDocuments(DocumentId),
    VersionNo    INT            NOT NULL,
    ContentHash  CHAR(64)       NOT NULL,
    FileName     NVARCHAR(260)  NOT NULL,
    SizeBytes    BIGINT         NOT NULL,
    Status       VARCHAR(12)    NOT NULL CONSTRAINT CK_KnowledgeVersions_Status CHECK (Status IN ('Indexed', 'Failed', 'Superseded')),
    ChunkCount   INT            NOT NULL CONSTRAINT DF_KnowledgeVersions_Chunks DEFAULT (0),
    Error        NVARCHAR(500)  NULL,
    IngestedAt   DATETIME2(0)   NOT NULL CONSTRAINT DF_KnowledgeVersions_At DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT UQ_KnowledgeVersions_DocVersion UNIQUE (DocumentId, VersionNo)
);
GO
IF OBJECT_ID('dbo.KnowledgeChunks') IS NULL
CREATE TABLE dbo.KnowledgeChunks
(
    ChunkId         BIGINT IDENTITY(1,1) CONSTRAINT PK_KnowledgeChunks PRIMARY KEY,
    DocumentId      INT            NOT NULL CONSTRAINT FK_KnowledgeChunks_Documents REFERENCES dbo.KnowledgeDocuments(DocumentId),
    VersionId       INT            NOT NULL CONSTRAINT FK_KnowledgeChunks_Versions REFERENCES dbo.KnowledgeDocumentVersions(VersionId),
    Ordinal         INT            NOT NULL,
    Section         NVARCHAR(300)  NULL,
    PageNumber      INT            NULL,
    ChunkText       NVARCHAR(MAX)  NOT NULL,
    ContentHash     CHAR(64)       NOT NULL,
    TokenCount      INT            NOT NULL,
    InjectionFlag   BIT            NOT NULL CONSTRAINT DF_KnowledgeChunks_Injection DEFAULT (0),
    EmbeddingModel  VARCHAR(60)    NULL,
    Embedding       VECTOR(768)    NULL,      -- nomic-embed-text; NULL when the embedding model was unavailable
    IsCurrent       BIT            NOT NULL CONSTRAINT DF_KnowledgeChunks_Current DEFAULT (1)
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_KnowledgeChunks_Current')
    CREATE INDEX IX_KnowledgeChunks_Current ON dbo.KnowledgeChunks(IsCurrent, DocumentId) INCLUDE (Ordinal, ContentHash);
GO
IF OBJECT_ID('dbo.IngestionRuns') IS NULL
CREATE TABLE dbo.IngestionRuns
(
    RunId           INT IDENTITY(1,1) CONSTRAINT PK_IngestionRuns PRIMARY KEY,
    TriggeredBy     VARCHAR(20)    NOT NULL,
    StartedAt       DATETIME2(0)   NOT NULL,
    FinishedAt      DATETIME2(0)   NULL,
    Seen            INT            NOT NULL CONSTRAINT DF_IngestionRuns_Seen DEFAULT (0),
    Added           INT            NOT NULL CONSTRAINT DF_IngestionRuns_Added DEFAULT (0),
    Updated         INT            NOT NULL CONSTRAINT DF_IngestionRuns_Updated DEFAULT (0),
    Unchanged       INT            NOT NULL CONSTRAINT DF_IngestionRuns_Unchanged DEFAULT (0),
    Removed         INT            NOT NULL CONSTRAINT DF_IngestionRuns_Removed DEFAULT (0),
    Failed          INT            NOT NULL CONSTRAINT DF_IngestionRuns_Failed DEFAULT (0),
    ChunksEmbedded  INT            NOT NULL CONSTRAINT DF_IngestionRuns_Embedded DEFAULT (0),
    Detail          NVARCHAR(MAX)  NULL
);
GO

/* ---------- AI request traces: one row per request, one per hook ---------- */
IF OBJECT_ID('dbo.AiTraces') IS NULL
CREATE TABLE dbo.AiTraces
(
    TraceId     UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_AiTraces PRIMARY KEY,
    UserId      INT            NULL CONSTRAINT FK_AiTraces_Users REFERENCES dbo.Users(UserId),
    ClientId    INT            NULL CONSTRAINT FK_AiTraces_Clients REFERENCES dbo.Clients(ClientId),
    Feature     VARCHAR(30)    NOT NULL,
    Route       VARCHAR(20)    NULL,
    Outcome     VARCHAR(12)    NOT NULL CONSTRAINT CK_AiTraces_Outcome CHECK (Outcome IN ('Answered', 'Abstained', 'Blocked', 'Fallback', 'Error')),
    ModelName   VARCHAR(60)    NULL,
    Question    NVARCHAR(1000) NULL,         -- after sensitive-data redaction
    Answer      NVARCHAR(MAX)  NULL,
    DurationMs  INT            NOT NULL,
    CreatedAt   DATETIME2(0)   NOT NULL CONSTRAINT DF_AiTraces_Created DEFAULT (SYSUTCDATETIME())
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_AiTraces_Created')
    CREATE INDEX IX_AiTraces_Created ON dbo.AiTraces(CreatedAt DESC);
GO
IF OBJECT_ID('dbo.AiTraceStages') IS NULL
CREATE TABLE dbo.AiTraceStages
(
    TraceId     UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_AiTraceStages_Traces REFERENCES dbo.AiTraces(TraceId),
    Ordinal     INT            NOT NULL,
    Stage       VARCHAR(12)    NOT NULL,
    HookName    VARCHAR(40)    NOT NULL,
    Outcome     VARCHAR(10)    NOT NULL CONSTRAINT CK_AiTraceStages_Outcome CHECK (Outcome IN ('Passed', 'Modified', 'Blocked', 'Skipped', 'Failed')),
    DurationMs  INT            NOT NULL,
    Detail      NVARCHAR(2000) NULL,
    CONSTRAINT PK_AiTraceStages PRIMARY KEY (TraceId, Ordinal)
);
GO

/* ---------- RAG evaluation ---------- */
IF OBJECT_ID('dbo.RagEvalRuns') IS NULL
CREATE TABLE dbo.RagEvalRuns
(
    EvalRunId       INT IDENTITY(1,1) CONSTRAINT PK_RagEvalRuns PRIMARY KEY,
    DatasetVersion  VARCHAR(20)    NOT NULL,
    ConfigJson      NVARCHAR(MAX)  NOT NULL,
    MetricsJson     NVARCHAR(MAX)  NOT NULL,
    ResultsJson     NVARCHAR(MAX)  NULL,
    ModelName       VARCHAR(60)    NULL,
    CreatedAt       DATETIME2(0)   NOT NULL CONSTRAINT DF_RagEvalRuns_Created DEFAULT (SYSUTCDATETIME())
);
GO

/* ---------- Fine-tuning and classifier training: datasets, runs, metrics, models, evaluations ---------- */
IF OBJECT_ID('dbo.FineTuneDatasets') IS NULL
CREATE TABLE dbo.FineTuneDatasets
(
    DatasetVersion  VARCHAR(20)    NOT NULL CONSTRAINT PK_FineTuneDatasets PRIMARY KEY,
    Purpose         VARCHAR(20)    NOT NULL,
    TrainCount      INT            NOT NULL,
    ValidCount      INT            NOT NULL,
    TestCount       INT            NOT NULL,
    TaskCountsJson  NVARCHAR(MAX)  NULL,
    ManifestSha256  CHAR(64)       NULL,
    Path            NVARCHAR(400)  NULL,
    CreatedAt       DATETIME2(0)   NOT NULL
);
GO
IF OBJECT_ID('dbo.ModelVersions') IS NULL
CREATE TABLE dbo.ModelVersions
(
    ModelVersionId  INT IDENTITY(1,1) CONSTRAINT PK_ModelVersions PRIMARY KEY,
    Name            VARCHAR(80)    NOT NULL CONSTRAINT UQ_ModelVersions_Name UNIQUE,
    Kind            VARCHAR(16)    NOT NULL CONSTRAINT CK_ModelVersions_Kind CHECK (Kind IN ('BaseModel', 'LoraAdapter', 'MergedModel', 'Gguf', 'OllamaModel', 'Classifier', 'Embedding')),
    BaseModel       VARCHAR(80)    NULL,
    ParentId        INT            NULL CONSTRAINT FK_ModelVersions_Parent REFERENCES dbo.ModelVersions(ModelVersionId),
    ArtifactPath    NVARCHAR(400)  NULL,
    Sha256          CHAR(64)       NULL,
    SizeBytes       BIGINT         NULL,
    Licence         VARCHAR(60)    NULL,
    Notes           NVARCHAR(1000) NULL,
    CreatedAt       DATETIME2(0)   NOT NULL
);
GO
IF OBJECT_ID('dbo.TrainingRuns') IS NULL
CREATE TABLE dbo.TrainingRuns
(
    RunId               VARCHAR(40)    NOT NULL CONSTRAINT PK_TrainingRuns PRIMARY KEY,
    Kind                VARCHAR(10)    NOT NULL CONSTRAINT CK_TrainingRuns_Kind CHECK (Kind IN ('LoRA', 'MLP')),
    DatasetVersion      VARCHAR(20)    NULL,
    BaseModel           VARCHAR(80)    NULL,
    ConfigJson          NVARCHAR(MAX)  NOT NULL,
    Status              VARCHAR(12)    NOT NULL CONSTRAINT CK_TrainingRuns_Status CHECK (Status IN ('running', 'completed', 'stopped', 'failed')),
    StartedAt           DATETIME2(0)   NOT NULL,
    FinishedAt          DATETIME2(0)   NULL,
    Steps               INT            NULL,
    BestValidLoss       FLOAT          NULL,
    OutputModelVersionId INT           NULL CONSTRAINT FK_TrainingRuns_Model REFERENCES dbo.ModelVersions(ModelVersionId),
    RunFolder           NVARCHAR(400)  NULL
);
GO
IF OBJECT_ID('dbo.TrainingMetrics') IS NULL
CREATE TABLE dbo.TrainingMetrics
(
    RunId    VARCHAR(40)  NOT NULL CONSTRAINT FK_TrainingMetrics_Runs REFERENCES dbo.TrainingRuns(RunId),
    Step     INT          NOT NULL,
    Split    VARCHAR(5)   NOT NULL CONSTRAINT CK_TrainingMetrics_Split CHECK (Split IN ('train', 'valid')),
    Epoch    FLOAT        NULL,
    Loss     FLOAT        NOT NULL,
    Extra    NVARCHAR(400) NULL,
    CONSTRAINT PK_TrainingMetrics PRIMARY KEY (RunId, Split, Step)
);
GO
IF OBJECT_ID('dbo.ModelEvalRuns') IS NULL
CREATE TABLE dbo.ModelEvalRuns
(
    ModelEvalId     INT IDENTITY(1,1) CONSTRAINT PK_ModelEvalRuns PRIMARY KEY,
    ModelVersionId  INT            NULL CONSTRAINT FK_ModelEvalRuns_Model REFERENCES dbo.ModelVersions(ModelVersionId),
    ModelName       VARCHAR(80)    NOT NULL,
    DatasetVersion  VARCHAR(20)    NOT NULL,
    MetricsJson     NVARCHAR(MAX)  NOT NULL,
    ReportPath      NVARCHAR(400)  NULL,
    CreatedAt       DATETIME2(0)   NOT NULL
);
GO
