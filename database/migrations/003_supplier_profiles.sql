-- =============================================================================
-- Migration 003: Supplier Profiles, Regions, Document Vault, Subscriptions
-- =============================================================================
USE RfxDb;
GO

-- ─── NAICS CODES (reference table) ───────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='core' AND t.name='NaicsCodes')
CREATE TABLE core.NaicsCodes (
    Code        NVARCHAR(6)   NOT NULL,
    Title       NVARCHAR(300) NOT NULL,
    Sector      NVARCHAR(100) NOT NULL,
    SubsectorCode NVARCHAR(3) NOT NULL,
    CONSTRAINT PK_NaicsCodes PRIMARY KEY CLUSTERED (Code)
);
GO

-- ─── SERVICE REGIONS (reference table) ───────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='core' AND t.name='ServiceRegions')
CREATE TABLE core.ServiceRegions (
    Code            NVARCHAR(50)  NOT NULL,
    DisplayName     NVARCHAR(100) NOT NULL,
    RegionType      NVARCHAR(20)  NOT NULL  -- 'state', 'metro', 'national'
                        CONSTRAINT CHK_RegionType CHECK (RegionType IN ('state','metro','national')),
    AdjacentCodes   NVARCHAR(MAX) NULL,     -- JSON array of adjacent region codes
    CONSTRAINT PK_ServiceRegions PRIMARY KEY CLUSTERED (Code)
);
GO

-- ─── SUPPLIER PROFILES ───────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='supplier' AND t.name='SupplierProfiles')
CREATE TABLE supplier.SupplierProfiles (
    Id                      UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    CompanyName             NVARCHAR(200)    NOT NULL,
    Description             NVARCHAR(2000)   NULL,
    Website                 NVARCHAR(500)    NULL,
    YearFounded             SMALLINT         NULL,
    CompanySize             NVARCHAR(50)     NULL
                                CONSTRAINT CHK_CompanySize CHECK (CompanySize IN (
                                    '1-10','11-50','51-200','201-500','501-1000','1000+')),
    AnnualRevenueRange      NVARCHAR(50)     NULL,
    SubscriptionTier        NVARCHAR(30)     NOT NULL DEFAULT 'free_account'
                                CONSTRAINT CHK_SubTier CHECK (SubscriptionTier IN (
                                    'free_account','regional','national')),
    SubscriptionRegions     NVARCHAR(MAX)    NULL CHECK (ISJSON(SubscriptionRegions) = 1),
    ProfileCompletenessPct  TINYINT          NOT NULL DEFAULT 0,
    VerifiedBadgeStatus     NVARCHAR(20)     NOT NULL DEFAULT 'NOT_APPLIED'
                                CONSTRAINT CHK_BadgeStatus CHECK (VerifiedBadgeStatus IN (
                                    'NOT_APPLIED','PENDING','ACTIVE','EXPIRED')),
    VerifiedBadgeGrantedAt  DATETIME2(7)     NULL,
    VerifiedBadgeExpiresAt  DATETIME2(7)     NULL,
    StripeCustomerId        NVARCHAR(100)    NULL,
    Nmsdc                   BIT              NOT NULL DEFAULT 0,
    NmsdcCertExpiry         DATE             NULL,
    IsActive                BIT              NOT NULL DEFAULT 1,
    OnboardingComplete      BIT              NOT NULL DEFAULT 0,
    CreatedAt               DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    UpdatedAt               DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_SupplierProfiles PRIMARY KEY CLUSTERED (Id)
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_SupplierProfiles_Tier')
    CREATE INDEX IX_SupplierProfiles_Tier     ON supplier.SupplierProfiles (SubscriptionTier);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_SupplierProfiles_Active')
    CREATE INDEX IX_SupplierProfiles_Active   ON supplier.SupplierProfiles (IsActive);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_SupplierProfiles_Badge')
    CREATE INDEX IX_SupplierProfiles_Badge    ON supplier.SupplierProfiles (VerifiedBadgeStatus);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_SupplierProfiles_Stripe')
    CREATE INDEX IX_SupplierProfiles_Stripe   ON supplier.SupplierProfiles (StripeCustomerId)
        WHERE StripeCustomerId IS NOT NULL;
GO

-- ─── SUPPLIER NAICS CODES (many-to-many) ─────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='supplier' AND t.name='SupplierNaics')
CREATE TABLE supplier.SupplierNaics (
    SupplierId  UNIQUEIDENTIFIER NOT NULL
                    CONSTRAINT FK_SupNaics_Supplier REFERENCES supplier.SupplierProfiles(Id) ON DELETE CASCADE,
    NaicsCode   NVARCHAR(6)      NOT NULL
                    CONSTRAINT FK_SupNaics_Naics REFERENCES core.NaicsCodes(Code),
    IsPrimary   BIT              NOT NULL DEFAULT 0,
    CONSTRAINT PK_SupplierNaics PRIMARY KEY CLUSTERED (SupplierId, NaicsCode)
);
GO

-- ─── SUPPLIER SERVICE REGIONS (many-to-many) ─────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='supplier' AND t.name='SupplierRegions')
CREATE TABLE supplier.SupplierRegions (
    SupplierId  UNIQUEIDENTIFIER NOT NULL
                    CONSTRAINT FK_SupRegions_Supplier REFERENCES supplier.SupplierProfiles(Id) ON DELETE CASCADE,
    RegionCode  NVARCHAR(50)     NOT NULL
                    CONSTRAINT FK_SupRegions_Region REFERENCES core.ServiceRegions(Code),
    CONSTRAINT PK_SupplierRegions PRIMARY KEY CLUSTERED (SupplierId, RegionCode)
);
GO

-- ─── SUPPLIER DOCUMENTS ──────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='supplier' AND t.name='SupplierDocuments')
CREATE TABLE supplier.SupplierDocuments (
    Id              UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    SupplierId      UNIQUEIDENTIFIER NOT NULL
                        CONSTRAINT FK_SupDocs_Supplier REFERENCES supplier.SupplierProfiles(Id),
    DocType         NVARCHAR(50)     NOT NULL
                        CONSTRAINT CHK_DocType CHECK (DocType IN (
                            'COI','W9','BUSINESS_LICENSE','MBE_CERT','WBE_CERT',
                            'DBE_CERT','REFERENCES','CAPABILITY_STATEMENT','OTHER')),
    DisplayName     NVARCHAR(200)    NOT NULL,
    BlobStorageKey  NVARCHAR(500)    NOT NULL,
    FileSizeBytes   INT              NULL,
    MimeType        NVARCHAR(100)    NULL,
    ScanStatus      NVARCHAR(20)     NOT NULL DEFAULT 'PENDING'
                        CONSTRAINT CHK_ScanStatus CHECK (ScanStatus IN (
                            'PENDING','CLEAN','INFECTED','FAILED')),
    ScanCompletedAt DATETIME2(7)     NULL,
    ExpiresAt       DATE             NULL,
    IsActive        BIT              NOT NULL DEFAULT 1,
    UploadedAt      DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_SupplierDocuments PRIMARY KEY CLUSTERED (Id)
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_SupDocs_SupplierId')
    CREATE INDEX IX_SupDocs_SupplierId ON supplier.SupplierDocuments (SupplierId, DocType, IsActive);
GO

-- ─── SUBSCRIPTION PAYMENTS ───────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='supplier' AND t.name='SubscriptionPayments')
CREATE TABLE supplier.SubscriptionPayments (
    Id                  UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    SupplierId          UNIQUEIDENTIFIER NOT NULL
                            CONSTRAINT FK_SubPay_Supplier REFERENCES supplier.SupplierProfiles(Id),
    PlanTier            NVARCHAR(30)     NOT NULL,
    PlanRegions         NVARCHAR(MAX)    NULL CHECK (ISJSON(PlanRegions) = 1),
    AmountCents         BIGINT           NOT NULL,  -- BIGINT: supports enterprise contracts up to $92 quadrillion
    BillingCycle        NVARCHAR(10)     NOT NULL
                            CONSTRAINT CHK_BillingCycle CHECK (BillingCycle IN ('monthly','annual')),
    BillingPeriodStart  DATETIME2(7)     NOT NULL,
    BillingPeriodEnd    DATETIME2(7)     NOT NULL,
    PaidAt              DATETIME2(7)     NULL,
    PaymentStatus       NVARCHAR(20)     NOT NULL DEFAULT 'PENDING'
                            CONSTRAINT CHK_PayStatus CHECK (PaymentStatus IN (
                                'PENDING','PAID','FAILED','REFUNDED','CANCELLED')),
    StripePaymentIntentId NVARCHAR(200)  NULL,
    CreatedAt           DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_SubscriptionPayments PRIMARY KEY CLUSTERED (Id)
);
GO

-- ─── SUPPLIER TENANT CONTEXT (per-tenant relationship data) ──────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='supplier' AND t.name='SupplierTenantContext')
CREATE TABLE supplier.SupplierTenantContext (
    SupplierId      UNIQUEIDENTIFIER NOT NULL
                        CONSTRAINT FK_STC_Supplier REFERENCES supplier.SupplierProfiles(Id),
    TenantId        UNIQUEIDENTIFIER NOT NULL
                        CONSTRAINT FK_STC_Tenant REFERENCES core.Tenants(Id),
    IsPreferred     BIT              NOT NULL DEFAULT 0,
    IsBlocked       BIT              NOT NULL DEFAULT 0,
    BuyerNotes      NVARCHAR(2000)   NULL,
    PerformanceScore DECIMAL(5,2)    NULL,
    TotalBids       INT              NOT NULL DEFAULT 0,
    TotalAwards     INT              NOT NULL DEFAULT 0,
    CreatedAt       DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    UpdatedAt       DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_SupplierTenantContext PRIMARY KEY CLUSTERED (SupplierId, TenantId)
);

CREATE INDEX IX_STC_TenantLookup ON supplier.SupplierTenantContext (TenantId, IsBlocked, IsPreferred)
    INCLUDE (SupplierId, PerformanceScore, TotalBids, TotalAwards);  -- Covers directory filter queries
GO

-- ─── SUPPLIER TEAM MEMBERS ───────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='supplier' AND t.name='SupplierTeamMembers')
CREATE TABLE supplier.SupplierTeamMembers (
    Id          UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    SupplierId  UNIQUEIDENTIFIER NOT NULL
                    CONSTRAINT FK_STM_Supplier REFERENCES supplier.SupplierProfiles(Id),
    UserId      UNIQUEIDENTIFIER NOT NULL
                    CONSTRAINT FK_STM_User REFERENCES core.Users(Id),
    TeamRole    NVARCHAR(20)     NOT NULL DEFAULT 'CONTRIBUTOR'
                    CONSTRAINT CHK_TeamRole CHECK (TeamRole IN ('OWNER','ADMIN','CONTRIBUTOR')),
    CreatedAt   DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_SupplierTeam PRIMARY KEY CLUSTERED (SupplierId, UserId)
);
GO

-- Add FK from Users to SupplierProfiles (deferred until table exists)
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name='FK_Users_Supplier')
    ALTER TABLE core.Users
        ADD CONSTRAINT FK_Users_Supplier
        FOREIGN KEY (SupplierId) REFERENCES supplier.SupplierProfiles(Id);
GO

PRINT 'Migration 003 complete: Supplier profiles, NAICS, regions, documents, payments, team';
GO
