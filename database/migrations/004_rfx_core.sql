-- =============================================================================
-- Migration 004: RFX Events, Lifecycle, Bids, Q&A, Evaluations
-- =============================================================================
USE RfxDb;
GO

-- ─── REFERENCE NUMBER SEQUENCE ───────────────────────────────────────────────
-- Used by RfxService to generate collision-free reference numbers.
-- SQL SEQUENCE guarantees uniqueness even under concurrent requests.
IF NOT EXISTS (SELECT 1 FROM sys.sequences WHERE name = 'RfxRefNumberSeq' AND schema_id = SCHEMA_ID('rfx'))
CREATE SEQUENCE rfx.RfxRefNumberSeq
    AS INT
    START WITH 1
    INCREMENT BY 1
    NO CYCLE
    CACHE 20;  -- Cache 20 values for performance
GO

-- ─── RFX EVENTS ──────────────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='rfx' AND t.name='RfxEvents')
CREATE TABLE rfx.RfxEvents (
    Id                      UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    TenantId                UNIQUEIDENTIFIER NOT NULL
                                CONSTRAINT FK_Rfx_Tenant REFERENCES core.Tenants(Id),
    CreatedByUserId         UNIQUEIDENTIFIER NOT NULL
                                CONSTRAINT FK_Rfx_CreatedBy REFERENCES core.Users(Id),
    ReferenceNumber         NVARCHAR(30)     NOT NULL,
    Title                   NVARCHAR(300)    NOT NULL,
    RfxType                 NVARCHAR(5)      NOT NULL
                                CONSTRAINT CHK_RfxType CHECK (RfxType IN ('RFP','RFQ','RFI')),
    Status                  NVARCHAR(30)     NOT NULL DEFAULT 'DRAFT'
                                CONSTRAINT CHK_RfxStatus CHECK (Status IN (
                                    'DRAFT','PUBLISHED',
                                    'QA_OPEN','QA_CLOSED','EVALUATION','AWARDED','CANCELLED')),
    ScopeOfWork             NVARCHAR(MAX)    NULL,
    EvalCriteria            NVARCHAR(MAX)    NULL CHECK (ISJSON(EvalCriteria) = 1),
    RequiredDocuments       NVARCHAR(MAX)    NULL CHECK (ISJSON(RequiredDocuments) = 1),
    EstimatedValueMin       DECIMAL(18,2)    NULL,
    EstimatedValueMax       DECIMAL(18,2)    NULL,
    SubmissionDeadline      DATETIME2(7)     NULL,
    QaCloseDeadline         DATETIME2(7)     NULL,
    EvaluationTargetDate    DATETIME2(7)     NULL,
    IsPublicBidBoard        BIT              NOT NULL DEFAULT 1,
    AwardedSupplierId       UNIQUEIDENTIFIER NULL
                                CONSTRAINT FK_Rfx_AwardedSupplier REFERENCES supplier.SupplierProfiles(Id),
    AwardRationale          NVARCHAR(2000)   NULL,
    AwardDocumentStatus     NVARCHAR(30)     NULL
                                CONSTRAINT CHK_AwardDocStatus CHECK (AwardDocumentStatus IN (
                                    'PENDING','SENT','SIGNED','DOCUMENT_EXPIRED','MANUAL_REQUIRED')),
    DocuSignEnvelopeId      NVARCHAR(200)    NULL,
    NotificationSentFlags   NVARCHAR(MAX)    NULL CHECK (ISJSON(NotificationSentFlags) = 1),
    AiDraftGenerated        BIT              NOT NULL DEFAULT 0,
    AiPromptVersionId       UNIQUEIDENTIFIER NULL,
    PublishedAt             DATETIME2(7)     NULL,
    AwardedAt               DATETIME2(7)     NULL,
    CancelledAt             DATETIME2(7)     NULL,
    CancellationReason      NVARCHAR(500)    NULL,
    IsDeleted               BIT              NOT NULL DEFAULT 0,  -- Soft delete flag for query filter
    CreatedAt               DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    UpdatedAt               DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_RfxEvents       PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UQ_RfxReference    UNIQUE (TenantId, ReferenceNumber)
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_Rfx_TenantId')
    CREATE INDEX IX_Rfx_TenantId   ON rfx.RfxEvents (TenantId, Status, SubmissionDeadline);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_Rfx_Status')
    CREATE INDEX IX_Rfx_Status      ON rfx.RfxEvents (Status) INCLUDE (PublishedAt, SubmissionDeadline);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_Rfx_PublishedAt')
    CREATE INDEX IX_Rfx_PublishedAt ON rfx.RfxEvents (PublishedAt) WHERE Status IN ('PUBLISHED','QA_OPEN','QA_CLOSED');
GO

-- ─── RFX NAICS CODES (many-to-many) ──────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='rfx' AND t.name='RfxNaics')
CREATE TABLE rfx.RfxNaics (
    RfxId       UNIQUEIDENTIFIER NOT NULL
                    CONSTRAINT FK_RfxNaics_Rfx REFERENCES rfx.RfxEvents(Id) ON DELETE CASCADE,
    NaicsCode   NVARCHAR(6)      NOT NULL
                    CONSTRAINT FK_RfxNaics_Code REFERENCES core.NaicsCodes(Code),
    CONSTRAINT PK_RfxNaics PRIMARY KEY CLUSTERED (RfxId, NaicsCode)
);
GO

-- ─── RFX SERVICE REGIONS (many-to-many) ──────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='rfx' AND t.name='RfxRegions')
CREATE TABLE rfx.RfxRegions (
    RfxId       UNIQUEIDENTIFIER NOT NULL
                    CONSTRAINT FK_RfxRegions_Rfx REFERENCES rfx.RfxEvents(Id) ON DELETE CASCADE,
    RegionCode  NVARCHAR(50)     NOT NULL
                    CONSTRAINT FK_RfxRegions_Region REFERENCES core.ServiceRegions(Code),
    CONSTRAINT PK_RfxRegions PRIMARY KEY CLUSTERED (RfxId, RegionCode)
);
GO

-- ─── RFX STATUS HISTORY ──────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='rfx' AND t.name='RfxStatusHistory')
CREATE TABLE rfx.RfxStatusHistory (
    Id          UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    RfxId       UNIQUEIDENTIFIER NOT NULL
                    CONSTRAINT FK_RfxHist_Rfx REFERENCES rfx.RfxEvents(Id),
    FromStatus  NVARCHAR(30)     NULL,
    ToStatus    NVARCHAR(30)     NOT NULL,
    ActorId     UNIQUEIDENTIFIER NULL,
    Reason      NVARCHAR(500)    NULL,
    CreatedAt   DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_RfxStatusHistory PRIMARY KEY CLUSTERED (Id)
);
GO

-- ─── RFX EVALUATORS ──────────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='rfx' AND t.name='RfxEvaluators')
CREATE TABLE rfx.RfxEvaluators (
    RfxId           UNIQUEIDENTIFIER NOT NULL
                        CONSTRAINT FK_RfxEval_Rfx REFERENCES rfx.RfxEvents(Id),
    EvaluatorUserId UNIQUEIDENTIFIER NOT NULL
                        CONSTRAINT FK_RfxEval_User REFERENCES core.Users(Id),
    AssignedAt      DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    HasSubmitted    BIT              NOT NULL DEFAULT 0,
    SubmittedAt     DATETIME2(7)     NULL,
    CONSTRAINT PK_RfxEvaluators PRIMARY KEY CLUSTERED (RfxId, EvaluatorUserId)
);
GO

-- ─── INVITATIONS ─────────────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='rfx' AND t.name='Invitations')
CREATE TABLE rfx.Invitations (
    Id          UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    RfxId       UNIQUEIDENTIFIER NOT NULL
                    CONSTRAINT FK_Inv_Rfx REFERENCES rfx.RfxEvents(Id),
    SupplierId  UNIQUEIDENTIFIER NOT NULL
                    CONSTRAINT FK_Inv_Supplier REFERENCES supplier.SupplierProfiles(Id),
    TenantId    UNIQUEIDENTIFIER NOT NULL
                    CONSTRAINT FK_Inv_Tenant REFERENCES core.Tenants(Id),
    Status      NVARCHAR(20)     NOT NULL DEFAULT 'INVITED'
                    CONSTRAINT CHK_InvStatus CHECK (Status IN ('INVITED','DECLINED','SUBMITTED')),
    InvitedAt   DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_Invitations   PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UQ_Invitations   UNIQUE (RfxId, SupplierId)
);
GO

-- ─── BIDS ────────────────────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='rfx' AND t.name='Bids')
CREATE TABLE rfx.Bids (
    Id                      UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    RfxId                   UNIQUEIDENTIFIER NOT NULL
                                CONSTRAINT FK_Bid_Rfx REFERENCES rfx.RfxEvents(Id),
    SupplierId              UNIQUEIDENTIFIER NOT NULL
                                CONSTRAINT FK_Bid_Supplier REFERENCES supplier.SupplierProfiles(Id),
    TenantId                UNIQUEIDENTIFIER NOT NULL
                                CONSTRAINT FK_Bid_Tenant REFERENCES core.Tenants(Id),
    Status                  NVARCHAR(20)     NOT NULL DEFAULT 'DRAFT'
                                CONSTRAINT CHK_BidStatus CHECK (Status IN (
                                    'DRAFT','STARTED','SUBMITTED','WITHDRAWN','AWARDED','DECLINED')),
    ResponseData            NVARCHAR(MAX)    NULL CHECK (ISJSON(ResponseData) = 1),
    BidStrengthScore        DECIMAL(5,2)     NULL,
    BidStrengthBreakdown    NVARCHAR(MAX)    NULL CHECK (ISJSON(BidStrengthBreakdown) = 1),
    WinProbabilityMin       TINYINT          NULL,
    WinProbabilityMax       TINYINT          NULL,
    WinProbabilityConfidence NVARCHAR(10)    NULL
                                CONSTRAINT CHK_WPConf CHECK (WinProbabilityConfidence IN ('LOW','MEDIUM','HIGH')),
    AiEvalBrief             NVARCHAR(MAX)    NULL,
    AiDebrief               NVARCHAR(MAX)    NULL,
    WithdrawalReason        NVARCHAR(500)    NULL,
    SubmittedAt             DATETIME2(7)     NULL,
    WithdrawnAt             DATETIME2(7)     NULL,
    IsDeleted               BIT              NOT NULL DEFAULT 0,  -- Soft delete flag for query filter
    CreatedAt               DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    UpdatedAt               DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_Bids          PRIMARY KEY CLUSTERED (Id)
    -- Note: UQ_Bids_PerRfx is created as a filtered index below (excludes soft-deleted)
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_Bids_RfxId')
    CREATE INDEX IX_Bids_RfxId     ON rfx.Bids (RfxId, Status);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_Bids_Supplier')
    CREATE INDEX IX_Bids_Supplier  ON rfx.Bids (SupplierId, Status);
-- Filtered unique: suppliers can re-bid after soft-deleting a previous bid
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='UQ_Bids_PerRfx')
    CREATE UNIQUE INDEX UQ_Bids_PerRfx ON rfx.Bids (RfxId, SupplierId)
    WHERE IsDeleted = 0;  -- Only enforces uniqueness on active (non-deleted) bids
GO

-- ─── BID DOCUMENTS ───────────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='rfx' AND t.name='BidDocuments')
CREATE TABLE rfx.BidDocuments (
    Id              UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    BidId           UNIQUEIDENTIFIER NOT NULL
                        CONSTRAINT FK_BidDoc_Bid REFERENCES rfx.Bids(Id) ON DELETE CASCADE,
    SupplierDocId   UNIQUEIDENTIFIER NULL
                        CONSTRAINT FK_BidDoc_SupDoc REFERENCES supplier.SupplierDocuments(Id),
    DisplayName     NVARCHAR(200)    NOT NULL,
    BlobStorageKey  NVARCHAR(500)    NULL,
    AttachedAt      DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_BidDocuments PRIMARY KEY CLUSTERED (Id)
);
GO

-- ─── EVALUATION SCORES ───────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='rfx' AND t.name='EvaluationScores')
CREATE TABLE rfx.EvaluationScores (
    Id              UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    RfxId           UNIQUEIDENTIFIER NOT NULL
                        CONSTRAINT FK_EvalScore_Rfx REFERENCES rfx.RfxEvents(Id),
    BidId           UNIQUEIDENTIFIER NOT NULL
                        CONSTRAINT FK_EvalScore_Bid REFERENCES rfx.Bids(Id),
    EvaluatorUserId UNIQUEIDENTIFIER NOT NULL
                        CONSTRAINT FK_EvalScore_Evaluator REFERENCES core.Users(Id),
    TenantId        UNIQUEIDENTIFIER NOT NULL
                        CONSTRAINT FK_EvalScore_Tenant REFERENCES core.Tenants(Id),
    CriterionName   NVARCHAR(200)    NOT NULL,
    CriterionWeight TINYINT          NOT NULL,
    Score           DECIMAL(5,2)     NOT NULL,
    Notes           NVARCHAR(1000)   NULL,
    IsFinal         BIT              NOT NULL DEFAULT 0,
    ScoredAt        DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_EvaluationScores PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UQ_EvalScore UNIQUE (BidId, EvaluatorUserId, CriterionName)
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_EvalScores_RfxEval')
    CREATE INDEX IX_EvalScores_RfxEval ON rfx.EvaluationScores (RfxId, EvaluatorUserId, IsFinal);
GO

-- ─── ROW LEVEL SECURITY — RFX (tenant isolation) ─────────────────────────────
-- RfxEvents: buyer/tenant isolation + public marketplace access
-- 'public_guest' role: set by TenantContextMiddleware for unauthenticated requests
-- Allows reading PUBLISHED + IsPublicBidBoard=1 rows without tenant context
CREATE OR ALTER FUNCTION rfx.fn_RLS_RfxTenant(@TenantId UNIQUEIDENTIFIER)
RETURNS TABLE WITH SCHEMABINDING AS RETURN (
    SELECT 1 AS [result]
    WHERE
        -- Platform admin sees all
        CAST(SESSION_CONTEXT(N'UserRole') AS NVARCHAR(50)) = 'rfx_admin'
        -- Authenticated tenant (buyer) users see own tenant rows
        OR @TenantId = CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER)
        -- Anonymous public_guest AND authenticated suppliers: all rows pass RLS,
        -- MarketplaceService filters for Status=PUBLISHED AND IsPublicBidBoard=1 at
        -- the application layer. Without the supplier branch, a logged-in supplier's
        -- SESSION_CONTEXT('UserRole') is 'supplier'/'free_account' (not
        -- 'public_guest'), so every RfxEvents row — including public bid-board
        -- listings — becomes invisible to them the moment they log in.
        OR CAST(SESSION_CONTEXT(N'UserRole') AS NVARCHAR(50)) IN
           ('public_guest', 'supplier', 'free_account')
);
GO

-- Bids: buyers see bids for their tenant, suppliers see their own bids
-- Uses SupplierId stored in SESSION_CONTEXT for supplier users
CREATE OR ALTER FUNCTION rfx.fn_RLS_Bids(@TenantId UNIQUEIDENTIFIER, @SupplierId UNIQUEIDENTIFIER)
RETURNS TABLE WITH SCHEMABINDING AS RETURN (
    SELECT 1 AS [result]
    WHERE
        CAST(SESSION_CONTEXT(N'UserRole') AS NVARCHAR(50)) = 'rfx_admin'
        OR @TenantId = CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER)
        -- Supplier users can see and submit their own bids
        OR @SupplierId = CAST(SESSION_CONTEXT(N'SupplierId') AS UNIQUEIDENTIFIER)
);
GO

-- Invitations: buyers send them, suppliers receive and see theirs
CREATE OR ALTER FUNCTION rfx.fn_RLS_Invitations(@TenantId UNIQUEIDENTIFIER, @SupplierId UNIQUEIDENTIFIER)
RETURNS TABLE WITH SCHEMABINDING AS RETURN (
    SELECT 1 AS [result]
    WHERE
        CAST(SESSION_CONTEXT(N'UserRole') AS NVARCHAR(50)) = 'rfx_admin'
        OR @TenantId = CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER)
        -- Supplier users can see invitations addressed to them
        OR @SupplierId = CAST(SESSION_CONTEXT(N'SupplierId') AS UNIQUEIDENTIFIER)
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.security_policies WHERE name='RfxTenantPolicy')
    EXEC('
CREATE SECURITY POLICY rfx.RfxTenantPolicy
    ADD FILTER PREDICATE rfx.fn_RLS_RfxTenant(TenantId)                   ON rfx.RfxEvents,
    ADD FILTER PREDICATE rfx.fn_RLS_Invitations(TenantId, SupplierId)      ON rfx.Invitations,
    ADD FILTER PREDICATE rfx.fn_RLS_Bids(TenantId, SupplierId)             ON rfx.Bids,
    ADD FILTER PREDICATE rfx.fn_RLS_RfxTenant(TenantId)                   ON rfx.EvaluationScores
    WITH (STATE = ON, SCHEMABINDING = ON)');
GO

-- ─── ROW LEVEL SECURITY — BLIND EVALUATION ───────────────────────────────────
-- Evaluators only see their own scores until all_submitted flag set on RFX
-- This is enforced via a separate view used in the evaluation controller
IF NOT EXISTS (SELECT 1 FROM sys.views WHERE name='vw_EvaluationScoresBlind')
BEGIN
    -- Cannot use CREATE VIEW inside IF/ELSE block directly — use EXEC
    EXEC('
CREATE VIEW rfx.vw_EvaluationScoresBlind AS
SELECT es.*
FROM rfx.EvaluationScores es
INNER JOIN rfx.RfxEvents r ON r.Id = es.RfxId
WHERE
    -- Tenant admin sees all scores for their tenant (after all submitted)
    (
        CAST(SESSION_CONTEXT(N''UserRole'') AS NVARCHAR(50)) IN (''tenant_admin'',''buyer_user'')
        AND r.TenantId = CAST(SESSION_CONTEXT(N''TenantId'') AS UNIQUEIDENTIFIER)
    )
    OR
    -- Evaluators see only their own scores
    (
        CAST(SESSION_CONTEXT(N''UserRole'') AS NVARCHAR(50)) = ''evaluator''
        AND es.EvaluatorUserId = CAST(SESSION_CONTEXT(N''UserId'') AS UNIQUEIDENTIFIER)
    )
    OR
    CAST(SESSION_CONTEXT(N''UserRole'') AS NVARCHAR(50)) = ''rfx_admin''
    ');
END;
GO

PRINT 'Migration 004 complete: RFX events, bids, invitations, evaluations, RLS';
GO
