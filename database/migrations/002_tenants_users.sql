-- =============================================================================
-- Migration 002: Tenants and Users
-- =============================================================================
USE RfxDb;
GO

-- ─── TENANTS ─────────────────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='core' AND t.name='Tenants')
CREATE TABLE core.Tenants (
    Id                      UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    Name                    NVARCHAR(200)    NOT NULL,
    Slug                    NVARCHAR(100)    NOT NULL,
    LogoUrl                 NVARCHAR(500)    NULL,
    PrimaryColor            NVARCHAR(7)      NULL DEFAULT '#2066B2',
    SsoConfigured           BIT              NOT NULL DEFAULT 0,
    SsoProvider             NVARCHAR(50)     NULL,
    SsoMetadataUrl          NVARCHAR(500)    NULL,
    BrandingComplete        BIT              NOT NULL DEFAULT 0,
    TeamConfigured          BIT              NOT NULL DEFAULT 0,
    TemplatesActivated      BIT              NOT NULL DEFAULT 0,
    FirstRfxReady           BIT              NOT NULL DEFAULT 0,
    SetupCompletionPct      TINYINT          NOT NULL DEFAULT 0,
    Config                  NVARCHAR(MAX)    NULL CHECK (ISJSON(Config) = 1),
    IsActive                BIT              NOT NULL DEFAULT 1,
    CreatedAt               DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    UpdatedAt               DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_Tenants          PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UQ_Tenants_Slug     UNIQUE (Slug)
);
GO

-- ─── USERS ───────────────────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='core' AND t.name='Users')
CREATE TABLE core.Users (
    Id                      UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    Email                   NVARCHAR(320)    NOT NULL,
    PasswordHash            NVARCHAR(500)    NULL,   -- NULL for SSO-only users
    FullName                NVARCHAR(200)    NULL,
    Phone                   NVARCHAR(50)     NULL,
    Role                    NVARCHAR(50)     NOT NULL
                                CONSTRAINT CHK_Users_Role CHECK (Role IN (
                                    'rfx_admin',
                                    'tenant_admin',
                                    'buyer_user',
                                    'evaluator',
                                    'supplier',
                                    'free_account')),
    TenantId                UNIQUEIDENTIFIER NULL
                                CONSTRAINT FK_Users_Tenant REFERENCES core.Tenants(Id),
    SupplierId              UNIQUEIDENTIFIER NULL,   -- FK added in migration 003
    IsActive                BIT              NOT NULL DEFAULT 1,
    EmailVerified           BIT              NOT NULL DEFAULT 0,
    EmailVerificationToken  NVARCHAR(200)    NULL,
    PasswordResetToken      NVARCHAR(200)    NULL,
    PasswordResetExpiry     DATETIME2(7)     NULL,
    TokenVersion            INT              NOT NULL DEFAULT 0,
    FailedLoginAttempts     TINYINT          NOT NULL DEFAULT 0,
    LockoutUntil            DATETIME2(7)     NULL,
    LastLoginAt             DATETIME2(7)     NULL,
    RefreshTokenHash        NVARCHAR(500)    NULL,
    RefreshTokenExpiry      DATETIME2(7)     NULL,
    DoNotSell               BIT              NOT NULL DEFAULT 0,
    TermsAcceptedAt         DATETIME2(7)     NULL,
    CreatedAt               DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    UpdatedAt               DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_Users            PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UQ_Users_Email      UNIQUE (Email)
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_Users_TenantId')
    CREATE INDEX IX_Users_TenantId ON core.Users (TenantId) WHERE TenantId IS NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_Users_Role')
    CREATE INDEX IX_Users_Role     ON core.Users (Role);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_Users_Email')
    CREATE INDEX IX_Users_Email    ON core.Users (Email);
-- Token lookup indexes (used in WHERE clauses — full table scan without these)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_Users_RefreshToken')
    CREATE INDEX IX_Users_RefreshToken       ON core.Users (RefreshTokenHash)
        WHERE RefreshTokenHash IS NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_Users_EmailVerifyToken')
    CREATE INDEX IX_Users_EmailVerifyToken   ON core.Users (EmailVerificationToken)
        WHERE EmailVerificationToken IS NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_Users_PasswordResetToken')
    CREATE INDEX IX_Users_PasswordResetToken ON core.Users (PasswordResetToken)
        WHERE PasswordResetToken IS NOT NULL;
GO

-- ─── ROW LEVEL SECURITY — Users ──────────────────────────────────────────────
CREATE OR ALTER FUNCTION core.fn_RLS_TenantFilter(@TenantId UNIQUEIDENTIFIER)
RETURNS TABLE
WITH SCHEMABINDING
AS RETURN (
    SELECT 1 AS [result]
    WHERE
        -- rfx_admin sees all
        CAST(SESSION_CONTEXT(N'UserRole') AS NVARCHAR(50)) = 'rfx_admin'
        OR
        -- Tenant users see own tenant
        @TenantId = CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER)
        OR
        -- Supplier users: TenantId is NULL on their rows — always pass
        @TenantId IS NULL
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.security_policies WHERE name='TenantIsolationPolicy')
    EXEC('CREATE SECURITY POLICY core.TenantIsolationPolicy
        ADD FILTER PREDICATE core.fn_RLS_TenantFilter(TenantId) ON core.Users
        WITH (STATE = ON, SCHEMABINDING = ON)');
GO

PRINT 'Migration 002 complete: Tenants, Users, RLS policy';
GO
