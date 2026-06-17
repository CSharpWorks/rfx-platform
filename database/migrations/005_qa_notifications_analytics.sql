-- =============================================================================
-- Migration 005: Q&A, Supplier-RFX Matches, Notifications, Analytics, Webhooks
-- =============================================================================
USE RfxDb;
GO

-- ─── Q&A QUESTIONS ───────────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='rfx' AND t.name='QaQuestions')
CREATE TABLE rfx.QaQuestions (
    Id                  UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    RfxId               UNIQUEIDENTIFIER NOT NULL
                            CONSTRAINT FK_QaQ_Rfx REFERENCES rfx.RfxEvents(Id),
    SupplierId          UNIQUEIDENTIFIER NOT NULL
                            CONSTRAINT FK_QaQ_Supplier REFERENCES supplier.SupplierProfiles(Id),
    TenantId            UNIQUEIDENTIFIER NOT NULL
                            CONSTRAINT FK_QaQ_Tenant REFERENCES core.Tenants(Id),
    QuestionText        NVARCHAR(2000)   NOT NULL,
    Status              NVARCHAR(20)     NOT NULL DEFAULT 'PENDING'
                            CONSTRAINT CHK_QaStatus CHECK (Status IN ('PENDING','ANSWERED','CLOSED')),
    TopicClassification NVARCHAR(50)     NULL
                            CONSTRAINT CHK_QaTopic CHECK (TopicClassification IN (
                                'PRICING','TIMELINE','SCOPE','COMPLIANCE','TECHNICAL','OTHER')),
    SequenceNumber      INT              NOT NULL,
    CreatedAt           DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_QaQuestions PRIMARY KEY CLUSTERED (Id)
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_QaQ_Rfx')
    CREATE INDEX IX_QaQ_Rfx         ON rfx.QaQuestions (RfxId, Status, SequenceNumber);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_QaQ_Supplier')
    CREATE INDEX IX_QaQ_Supplier    ON rfx.QaQuestions (RfxId, SupplierId)
        WHERE SupplierId IS NOT NULL;
GO

-- ─── Q&A ANSWERS ─────────────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='rfx' AND t.name='QaAnswers')
CREATE TABLE rfx.QaAnswers (
    Id              UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    QuestionId      UNIQUEIDENTIFIER NOT NULL
                        CONSTRAINT FK_QaA_Question REFERENCES rfx.QaQuestions(Id),
    RfxId           UNIQUEIDENTIFIER NOT NULL
                        CONSTRAINT FK_QaA_Rfx REFERENCES rfx.RfxEvents(Id),
    TenantId        UNIQUEIDENTIFIER NOT NULL
                        CONSTRAINT FK_QaA_Tenant REFERENCES core.Tenants(Id),
    AnswerText      NVARCHAR(4000)   NOT NULL,
    AnsweredByUserId UNIQUEIDENTIFIER NOT NULL
                        CONSTRAINT FK_QaA_User REFERENCES core.Users(Id),
    ModifiesScope   BIT              NOT NULL DEFAULT 0,
    PublishedAt     DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_QaAnswers     PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UQ_QaA_Question  UNIQUE (QuestionId)
);
GO

-- ─── SUPPLIER RFX MATCHES ─────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='supplier' AND t.name='SupplierRfxMatches')
CREATE TABLE supplier.SupplierRfxMatches (
    Id                  UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    RfxId               UNIQUEIDENTIFIER NOT NULL
                            CONSTRAINT FK_Match_Rfx REFERENCES rfx.RfxEvents(Id),
    SupplierId          UNIQUEIDENTIFIER NOT NULL
                            CONSTRAINT FK_Match_Supplier REFERENCES supplier.SupplierProfiles(Id),
    MatchScore          TINYINT          NOT NULL,
    MatchLevel          NVARCHAR(10)     NOT NULL
                            CONSTRAINT CHK_MatchLevel CHECK (MatchLevel IN ('HIGH','MEDIUM','LOW')),
    NaicsExactScore     TINYINT          NOT NULL DEFAULT 0,
    NaicsAdjacentScore  TINYINT          NOT NULL DEFAULT 0,
    RegionExactScore    TINYINT          NOT NULL DEFAULT 0,
    RegionAdjacentScore TINYINT          NOT NULL DEFAULT 0,
    SizeScore           TINYINT          NOT NULL DEFAULT 0,
    AlertSent           BIT              NOT NULL DEFAULT 0,
    AlertSentAt         DATETIME2(7)     NULL,
    ComputedAt          DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_SupplierRfxMatches    PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UQ_SupplierRfxMatch      UNIQUE (RfxId, SupplierId)
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_Matches_Supplier')
    CREATE INDEX IX_Matches_Supplier ON supplier.SupplierRfxMatches (SupplierId, MatchLevel, MatchScore DESC);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_Matches_Rfx')
    CREATE INDEX IX_Matches_Rfx      ON supplier.SupplierRfxMatches (RfxId, MatchScore DESC);
GO

-- ─── WATCHLIST ────────────────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='supplier' AND t.name='Watchlist')
CREATE TABLE supplier.Watchlist (
    SupplierId  UNIQUEIDENTIFIER NOT NULL
                    CONSTRAINT FK_WL_Supplier REFERENCES supplier.SupplierProfiles(Id),
    RfxId       UNIQUEIDENTIFIER NOT NULL
                    CONSTRAINT FK_WL_Rfx REFERENCES rfx.RfxEvents(Id),
    SavedAt     DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_Watchlist PRIMARY KEY CLUSTERED (SupplierId, RfxId)
);
GO

-- ─── NOTIFICATIONS ────────────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='core' AND t.name='Notifications')
CREATE TABLE core.Notifications (
    Id                  UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    UserId              UNIQUEIDENTIFIER NOT NULL
                            CONSTRAINT FK_Notif_User REFERENCES core.Users(Id),
    SupplierId          UNIQUEIDENTIFIER NULL
                            CONSTRAINT FK_Notif_Supplier REFERENCES supplier.SupplierProfiles(Id),
    TenantId            UNIQUEIDENTIFIER NULL
                            CONSTRAINT FK_Notif_Tenant REFERENCES core.Tenants(Id),
    RfxId               UNIQUEIDENTIFIER NULL,
    NotificationType    NVARCHAR(50)     NOT NULL
                            CONSTRAINT CHK_NotifType CHECK (NotificationType IN (
                                'MATCH_ALERT','BID_SUBMITTED','QA_ANSWER','DEADLINE_REMINDER',
                                'AWARD_NOTIFICATION','DOCUMENT_EXPIRING','PAYMENT_FAILED',
                                'DOCUMENT_SCAN_FAILED','ADDENDUM_PUBLISHED')),
    Title               NVARCHAR(300)    NOT NULL,
    Message             NVARCHAR(1000)   NOT NULL,
    ActionUrl           NVARCHAR(500)    NULL,
    IsRead              BIT              NOT NULL DEFAULT 0,
    ReadAt              DATETIME2(7)     NULL,
    EmailSent           BIT              NOT NULL DEFAULT 0,
    EmailSentAt         DATETIME2(7)     NULL,
    CreatedAt           DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_Notifications PRIMARY KEY CLUSTERED (Id)
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_Notif_User')
    CREATE INDEX IX_Notif_User    ON core.Notifications (UserId, IsRead, CreatedAt DESC);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_Notif_Created')
    CREATE INDEX IX_Notif_Created ON core.Notifications (CreatedAt) WHERE IsRead = 0;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_Notif_SupplierAlert')
    CREATE INDEX IX_Notif_SupplierAlert ON core.Notifications (SupplierId, NotificationType, CreatedAt DESC)
        WHERE SupplierId IS NOT NULL;  -- Covers daily alert cap query in MatchingService
GO

-- Auto-purge: retain 90 days (managed by nightly maintenance job)

-- ─── NOTIFICATION PREFERENCES ─────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='core' AND t.name='NotificationPreferences')
CREATE TABLE core.NotificationPreferences (
    Id                  UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    UserId              UNIQUEIDENTIFIER NOT NULL
                            CONSTRAINT FK_NP_User REFERENCES core.Users(Id) ON DELETE CASCADE,
    NotificationType    NVARCHAR(50)     NOT NULL,
    InApp               BIT              NOT NULL DEFAULT 1,
    Email               BIT              NOT NULL DEFAULT 1,
    QuietHoursStart     TIME             NULL DEFAULT '22:00:00',
    QuietHoursEnd       TIME             NULL DEFAULT '08:00:00',
    CONSTRAINT PK_NotifPrefs        PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UQ_NotifPrefs_Type   UNIQUE (UserId, NotificationType)
    -- ON DELETE CASCADE: when user deleted, preferences deleted automatically
);
GO

-- ─── ANALYTICS MONTHLY ROLLUP ─────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='analytics' AND t.name='MonthlyRollup')
CREATE TABLE analytics.MonthlyRollup (
    Id              UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    EntityType      NVARCHAR(10)     NOT NULL
                        CONSTRAINT CHK_EntityType CHECK (EntityType IN ('tenant','supplier')),
    EntityId        UNIQUEIDENTIFIER NOT NULL,
    MeasureKey      NVARCHAR(10)     NOT NULL,  -- e.g. 'B-01', 'S-02'
    MeasureValue    DECIMAL(18,4)    NULL,
    PeriodMonth     DATE             NOT NULL,  -- First day of month
    ComputedAt      DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_MonthlyRollup        PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UQ_MonthlyRollup_Key    UNIQUE (EntityType, EntityId, MeasureKey, PeriodMonth)
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_Analytics_Entity')
    CREATE INDEX IX_Analytics_Entity  ON analytics.MonthlyRollup (EntityType, EntityId, PeriodMonth DESC);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_Analytics_Period')
    CREATE INDEX IX_Analytics_Period  ON analytics.MonthlyRollup (PeriodMonth, MeasureKey);
GO

-- ─── WEBHOOKS ─────────────────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='core' AND t.name='Webhooks')
CREATE TABLE core.Webhooks (
    Id              UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    TenantId        UNIQUEIDENTIFIER NOT NULL
                        CONSTRAINT FK_WH_Tenant REFERENCES core.Tenants(Id),
    Url             NVARCHAR(500)    NOT NULL,
    EventTypes      NVARCHAR(MAX)    NOT NULL CHECK (ISJSON(EventTypes) = 1),
    SecretKeyName   NVARCHAR(200)    NOT NULL,  -- Azure Key Vault secret name
    IsActive        BIT              NOT NULL DEFAULT 1,
    CreatedAt       DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_Webhooks PRIMARY KEY CLUSTERED (Id)
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='core' AND t.name='WebhookDeliveries')
CREATE TABLE core.WebhookDeliveries (
    Id              UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    WebhookId       UNIQUEIDENTIFIER NOT NULL
                        CONSTRAINT FK_WHD_Webhook REFERENCES core.Webhooks(Id),
    TenantId        UNIQUEIDENTIFIER NOT NULL,
    EventType       NVARCHAR(100)    NOT NULL,
    Payload         NVARCHAR(MAX)    NOT NULL,
    ResponseStatus  SMALLINT         NULL,
    ResponseBody    NVARCHAR(2000)   NULL,
    Success         BIT              NOT NULL DEFAULT 0,
    AttemptCount    TINYINT          NOT NULL DEFAULT 1,
    NextRetryAt     DATETIME2(7)     NULL,
    DeliveredAt     DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_WebhookDeliveries PRIMARY KEY CLUSTERED (Id)
);
GO

-- ─── AI PROMPT VERSIONS ──────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='core' AND t.name='AiPromptVersions')
CREATE TABLE core.AiPromptVersions (
    Id          UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    PromptName  NVARCHAR(100)    NOT NULL,
    Version     NVARCHAR(20)     NOT NULL,
    PromptText  NVARCHAR(MAX)    NOT NULL,
    Model       NVARCHAR(100)    NOT NULL DEFAULT 'claude-sonnet-4-6',
    IsActive    BIT              NOT NULL DEFAULT 1,
    CreatedAt   DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_AiPromptVersions     PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UQ_AiPromptVersion      UNIQUE (PromptName, Version)
);
GO

PRINT 'Migration 005 complete: Q&A, matches, watchlist, notifications, analytics, webhooks, AI prompts';
GO
