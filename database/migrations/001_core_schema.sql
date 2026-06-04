-- =============================================================================
-- RFX RFX PLATFORM — SQL SERVER 2025
-- Migration 001: Core Schema, Schemas, Audit Infrastructure
-- Target: SQL Server 2025 / Azure SQL
-- =============================================================================

USE master;
GO

IF NOT EXISTS (SELECT name FROM sys.databases WHERE name = 'RfxDb')
BEGIN
    CREATE DATABASE RfxDb
    COLLATE SQL_Latin1_General_CP1_CI_AS;
END
GO

USE RfxDb;
GO

-- ─── SCHEMAS ──────────────────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = 'core')
    EXEC('CREATE SCHEMA core');
GO
IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = 'rfx')
    EXEC('CREATE SCHEMA rfx');
GO
IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = 'supplier')
    EXEC('CREATE SCHEMA supplier');
GO
IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = 'analytics')
    EXEC('CREATE SCHEMA analytics');
GO
IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = 'audit')
    EXEC('CREATE SCHEMA audit');
GO

-- ─── AUDIT LOG ────────────────────────────────────────────────────────────────
-- Partitioned quarterly for 7-year retention
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='audit' AND t.name='AuditLog')
CREATE TABLE audit.AuditLog (
    Id               UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
    ActorId          UNIQUEIDENTIFIER NULL,
    Action           NVARCHAR(100)    NOT NULL,
    ResourceType     NVARCHAR(100)    NOT NULL,
    ResourceId       NVARCHAR(100)    NULL,
    OldValues        NVARCHAR(MAX)    NULL,  -- JSON
    NewValues        NVARCHAR(MAX)    NULL,  -- JSON
    IpAddress        NVARCHAR(45)     NULL,
    UserAgent        NVARCHAR(500)    NULL,
    TenantId         UNIQUEIDENTIFIER NULL,
    CreatedAt        DATETIME2(7)     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_AuditLog PRIMARY KEY CLUSTERED (Id, CreatedAt)
) ON [PRIMARY];
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_AuditLog_ActorId')
    CREATE INDEX IX_AuditLog_ActorId    ON audit.AuditLog (ActorId, CreatedAt DESC);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_AuditLog_TenantId')
    CREATE INDEX IX_AuditLog_TenantId   ON audit.AuditLog (TenantId, CreatedAt DESC);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_AuditLog_Resource')
    CREATE INDEX IX_AuditLog_Resource   ON audit.AuditLog (ResourceType, ResourceId);
GO

-- ─── SESSION CONTEXT HELPER (replaces PostgreSQL SET LOCAL) ──────────────────
-- Used by Row-Level Security policies
CREATE OR ALTER PROCEDURE core.SetSessionContext
    @TenantId   UNIQUEIDENTIFIER,
    @UserId     UNIQUEIDENTIFIER,
    @UserRole   NVARCHAR(50),
    @SupplierId UNIQUEIDENTIFIER = NULL  -- NULL for buyer/admin users
AS
BEGIN
    EXEC sp_set_session_context N'TenantId',   @TenantId,   @read_only = 0;
    EXEC sp_set_session_context N'UserId',     @UserId,     @read_only = 0;
    EXEC sp_set_session_context N'UserRole',   @UserRole,   @read_only = 0;
    EXEC sp_set_session_context N'SupplierId', @SupplierId, @read_only = 0;
END;
GO

PRINT 'Migration 001 complete: Core schema, audit infrastructure, session context';
GO
