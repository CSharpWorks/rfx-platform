using Microsoft.EntityFrameworkCore;
using Rfx.Api.Data;
using Rfx.Api.Entities;

namespace Rfx.Api.Services;

// =============================================================================
// TENANT SERVICE
// Manages tenant (buyer organization) configuration and onboarding.
// Sprint 2 full implementation — stub ensures DI resolution at startup.
// =============================================================================
public interface ITenantService
{
    Task<Tenant?>  GetByIdAsync(Guid tenantId);
    Task<Tenant>   UpdateSetupAsync(Guid tenantId, bool branding, bool team,
                       bool templates, bool sso);
    Task<int>      CalculateSetupPctAsync(Guid tenantId);
}

public class TenantService(
    RfxDbContext    db,
    ILogger<TenantService>  logger) : ITenantService
{
    public async Task<Tenant?> GetByIdAsync(Guid tenantId)
        => await db.Tenants.FindAsync(tenantId);

    public async Task<Tenant> UpdateSetupAsync(Guid tenantId, bool branding,
        bool team, bool templates, bool sso)
    {
        var tenant = await db.Tenants.FindAsync(tenantId)
            ?? throw new InvalidOperationException($"Tenant {tenantId} not found.");

        tenant.BrandingComplete   = branding;
        tenant.TeamConfigured     = team;
        tenant.TemplatesActivated = templates;
        tenant.SsoConfigured      = sso;
        tenant.SetupCompletionPct = (byte)CalculatePct(tenant);

        await db.SaveChangesAsync();
        logger.LogInformation("Tenant {TenantId} setup updated — {Pct}% complete",
            tenantId, tenant.SetupCompletionPct);
        return tenant;
    }

    public async Task<int> CalculateSetupPctAsync(Guid tenantId)
    {
        var t = await db.Tenants.FindAsync(tenantId);
        return t is null ? 0 : CalculatePct(t);
    }

    private static int CalculatePct(Tenant t) =>
        new[] { t.BrandingComplete, t.TeamConfigured,
                t.TemplatesActivated, t.SsoConfigured, t.FirstRfxReady }
            .Count(b => b) * 20;
}

// =============================================================================
// USER SERVICE
// Manages user accounts within a tenant: invite, deactivate, role changes.
// Sprint 2 full implementation — stub ensures DI resolution at startup.
// =============================================================================
public interface IUserService
{
    Task<User?>    GetByIdAsync(Guid userId);
    Task<List<User>> GetByTenantAsync(Guid tenantId);
    Task<User>     InviteAsync(Guid tenantId, string email, string role);
    Task           DeactivateAsync(Guid userId, Guid tenantId);
    Task           UpdateRoleAsync(Guid userId, Guid tenantId, string newRole);
}

public class UserService(
    RfxDbContext   db,
    IEmailService          emailService,
    ILogger<UserService>   logger) : IUserService
{
    public async Task<User?> GetByIdAsync(Guid userId)
        => await db.Users.Include(u => u.Tenant).FirstOrDefaultAsync(u => u.Id == userId);

    public async Task<List<User>> GetByTenantAsync(Guid tenantId)
        => await db.Users.Where(u => u.TenantId == tenantId && u.IsActive)
                         .OrderBy(u => u.FullName)
                         .ToListAsync();

    public async Task<User> InviteAsync(Guid tenantId, string email, string role)
    {
        if (await db.Users.AnyAsync(u => u.Email == email.ToLower()))
            throw new InvalidOperationException("A user with this email already exists.");

        var inviteToken = Convert.ToBase64String(
            System.Security.Cryptography.RandomNumberGenerator.GetBytes(32))
            .Replace("+","-").Replace("/","_").TrimEnd('=');

        var user = new User {
            Email     = email.ToLower().Trim(),
            Role      = role,
            TenantId  = tenantId,
            IsActive  = true,
            EmailVerificationToken = inviteToken
        };

        db.Users.Add(user);
        await db.SaveChangesAsync();

        _ = emailService.SendEmailVerificationAsync(user.Email, inviteToken);
        logger.LogInformation("User {Email} invited to tenant {TenantId} with role {Role}",
            email, tenantId, role);
        return user;
    }

    public async Task DeactivateAsync(Guid userId, Guid tenantId)
    {
        var user = await db.Users
            .FirstOrDefaultAsync(u => u.Id == userId && u.TenantId == tenantId)
            ?? throw new InvalidOperationException("User not found in tenant.");
        user.IsActive = false;
        await db.SaveChangesAsync();
    }

    public async Task UpdateRoleAsync(Guid userId, Guid tenantId, string newRole)
    {
        var validRoles = new[] { "tenant_admin", "buyer_user", "evaluator" };
        if (!validRoles.Contains(newRole))
            throw new ArgumentException($"Invalid role: {newRole}");

        var user = await db.Users
            .FirstOrDefaultAsync(u => u.Id == userId && u.TenantId == tenantId)
            ?? throw new InvalidOperationException("User not found in tenant.");

        user.Role = newRole;
        await db.SaveChangesAsync();
    }
}

// =============================================================================
// DOCUMENT SERVICE
// Handles supplier document upload confirmation, scan status updates,
// and SAS URL generation for secure client-side uploads to Azure Blob.
// Sprint 2 full implementation — stub ensures DI resolution at startup.
// =============================================================================
public interface IDocumentService
{
    Task<string>        GetPresignedUploadUrlAsync(Guid supplierId, string blobKey,
                            string contentType, TimeSpan expiry);
    Task<SupplierDocument> ConfirmUploadAsync(Guid supplierId, string blobKey,
                            string docType, string displayName);
    Task                UpdateScanStatusAsync(Guid documentId, string scanStatus);
    Task                ExpireDocumentAsync(Guid documentId);
    Task<List<SupplierDocument>> GetActiveDocumentsAsync(Guid supplierId);
}

public class DocumentService(
    RfxDbContext      db,
    IBlobStorageService        blob,
    INotificationService       notifications,
    ILogger<DocumentService>   logger) : IDocumentService
{
    public async Task<string> GetPresignedUploadUrlAsync(Guid supplierId,
        string blobKey, string contentType, TimeSpan expiry)
    {
        return await blob.GeneratePresignedUploadUrlAsync(blobKey, contentType, expiry);
    }

    public async Task<SupplierDocument> ConfirmUploadAsync(Guid supplierId,
        string blobKey, string docType, string displayName)
    {
        // Deactivate any existing document of the same type
        var existing = await db.SupplierDocuments
            .Where(d => d.SupplierId == supplierId && d.DocType == docType && d.IsActive)
            .ToListAsync();
        existing.ForEach(d => d.IsActive = false);

        var doc = new SupplierDocument {
            SupplierId     = supplierId,
            DocType        = docType,
            DisplayName    = displayName,
            BlobStorageKey = blobKey,
            ScanStatus     = "PENDING",
            IsActive       = true
        };

        db.SupplierDocuments.Add(doc);
        await db.SaveChangesAsync();

        logger.LogInformation("Document {DocType} uploaded for supplier {SupplierId}", docType, supplierId);
        return doc;
    }

    public async Task UpdateScanStatusAsync(Guid documentId, string scanStatus)
    {
        var doc = await db.SupplierDocuments.FindAsync(documentId);
        if (doc is null) return;

        doc.ScanStatus      = scanStatus;
        doc.ScanCompletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        if (scanStatus == "INFECTED")
        {
            logger.LogWarning("Malware detected in document {DocumentId}", documentId);
            await notifications.SendDocumentScanFailedAsync(doc.SupplierId, doc.DisplayName);
        }
    }

    public async Task ExpireDocumentAsync(Guid documentId)
    {
        var doc = await db.SupplierDocuments.FindAsync(documentId);
        if (doc is null) return;
        doc.IsActive = false;
        await db.SaveChangesAsync();
    }

    public async Task<List<SupplierDocument>> GetActiveDocumentsAsync(Guid supplierId)
        => await db.SupplierDocuments
            .Where(d => d.SupplierId == supplierId && d.IsActive)
            .OrderByDescending(d => d.UploadedAt)
            .ToListAsync();
}
