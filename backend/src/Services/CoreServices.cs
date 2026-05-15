using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using System.Text.Json;
using Rfx.Api.Data;
using Rfx.Api.DTOs;
using Rfx.Api.Entities;

namespace Rfx.Api.Services;

// SUPPLIER SERVICE
public interface ISupplierService
{
    Task<SupplierProfileDto>  GetProfileAsync(Guid supplierId);
    Task<SupplierProfileDto>  UpdateProfileAsync(Guid supplierId, UpdateSupplierProfileRequest req);
    Task                      UpdateDocumentScanStatusAsync(Guid docId, string scanStatus);
    Task<PresignedUrlResponse> GetPresignedUploadUrlAsync(Guid supplierId, PresignedUrlRequest req);
    Task                      ConfirmDocumentUploadAsync(Guid supplierId, string blobKey,
                                    string docType, string displayName);
    Task                      RecalculateCompletenessPctAsync(Guid supplierId);
    Task<List<SupplierDirectoryItemDto>> GetDirectoryAsync(Guid tenantId, SupplierDirectoryFilter filter);
    Task                      SetPreferredAsync(Guid supplierId, Guid tenantId, bool isPreferred);
    Task                      SetBlockedAsync(Guid supplierId, Guid tenantId, bool isBlocked);
}

public class SupplierService(
    RfxDbContext   db,
    IBlobStorageService    blob,
    INotificationService   notifications) : ISupplierService
{
    public async Task<SupplierProfileDto> GetProfileAsync(Guid supplierId)
    {
        var sp = await db.SupplierProfiles
            .Include(s => s.NaicsCodes)
            .Include(s => s.Regions)
            .Include(s => s.Documents.Where(d => d.IsActive))
            .FirstOrDefaultAsync(s => s.Id == supplierId)
            ?? throw new InvalidOperationException("Supplier not found.");

        return MapDto(sp);
    }

    public async Task<SupplierProfileDto> UpdateProfileAsync(
        Guid supplierId, UpdateSupplierProfileRequest req)
    {
        var sp = await db.SupplierProfiles
            .Include(s => s.NaicsCodes)
            .Include(s => s.Regions)
            .FirstOrDefaultAsync(s => s.Id == supplierId)
            ?? throw new InvalidOperationException("Supplier not found.");

        if (req.Description        is not null) sp.Description        = req.Description;
        if (req.Website            is not null) sp.Website            = req.Website;
        if (req.YearFounded        is not null) sp.YearFounded        = req.YearFounded;
        if (req.CompanySize        is not null) sp.CompanySize        = req.CompanySize;
        if (req.AnnualRevenueRange is not null) sp.AnnualRevenueRange = req.AnnualRevenueRange;

        if (req.NaicsCodes is not null)
        {
            db.SupplierNaics.RemoveRange(sp.NaicsCodes);
            db.SupplierNaics.AddRange(req.NaicsCodes.Select(c => new SupplierNaics {
                SupplierId = supplierId, NaicsCode = c
            }));
        }

        if (req.Regions is not null)
        {
            // Replace regions atomically — if AddRange fails, RemoveRange is rolled back
            // db.SaveChangesAsync handles this within the same transaction unit
            // EF Core tracks both operations together — either both commit or both rollback
            db.SupplierRegions.RemoveRange(sp.Regions);
            foreach (var regionCode in req.Regions.Distinct())
            {
                db.SupplierRegions.Add(new SupplierRegion {
                    SupplierId = supplierId, RegionCode = regionCode
                });
            }
        }

        await db.SaveChangesAsync();
        await RecalculateCompletenessPctAsync(supplierId);

        return await GetProfileAsync(supplierId);
    }

    public async Task UpdateDocumentScanStatusAsync(Guid docId, string scanStatus)
    {
        var doc = await db.SupplierDocuments.FindAsync(docId);
        if (doc is null) return;

        doc.ScanStatus     = scanStatus;
        doc.ScanCompletedAt= DateTime.UtcNow;
        await db.SaveChangesAsync();

        await RecalculateCompletenessPctAsync(doc.SupplierId);

        if (scanStatus == "INFECTED")
            await notifications.SendDocumentScanFailedAsync(doc.SupplierId, doc.DisplayName);
    }

    public async Task<PresignedUrlResponse> GetPresignedUploadUrlAsync(
        Guid supplierId, PresignedUrlRequest req)
    {
        var blobKey = $"suppliers/{supplierId}/documents/{Guid.NewGuid():N}/{req.FileName}";
        var url     = await blob.GeneratePresignedUploadUrlAsync(blobKey, req.ContentType,
                          TimeSpan.FromMinutes(15));
        return new PresignedUrlResponse {
            UploadUrl = url,
            BlobKey   = blobKey,
            ExpiresAt = DateTime.UtcNow.AddMinutes(15)
        };
    }

    public async Task ConfirmDocumentUploadAsync(
        Guid supplierId, string blobKey, string docType, string displayName)
    {
        db.SupplierDocuments.Add(new SupplierDocument {
            SupplierId     = supplierId,
            DocType        = docType,
            DisplayName    = displayName,
            BlobStorageKey = blobKey,
            ScanStatus     = "PENDING",
            IsActive       = true
        });
        await db.SaveChangesAsync();

        // Trigger ClamAV scan via Service Bus (stub — full implementation Sprint 5)
        // await serviceBus.SendAsync("rfx-events", "document.scan_requested", new { blobKey, supplierId });
    }

    public async Task RecalculateCompletenessPctAsync(Guid supplierId)
    {
        var sp = await db.SupplierProfiles
            .Include(s => s.NaicsCodes)
            .Include(s => s.Regions)
            .Include(s => s.Documents.Where(d => d.IsActive && d.ScanStatus == "CLEAN"))
            .FirstOrDefaultAsync(s => s.Id == supplierId);
        if (sp is null) return;

        // Formula per PRD Section 8.3
        var hasDesc     = !string.IsNullOrEmpty(sp.Description) && sp.Description.Length >= 150;
        var infoScore   = sp.CompanyName.Length > 0 ? (hasDesc ? 20 : 10) : 0;
        var naicsScore  = sp.NaicsCodes.Count >= 2 ? 20 : sp.NaicsCodes.Count >= 1 ? 10 : 0;
        var regionScore = sp.Regions.Any() ? 20 : 0;
        var docScore    = Math.Min(sp.Documents.Count * 7, 35);
        var webScore    = !string.IsNullOrEmpty(sp.Website) ? 5 : 0;

        sp.ProfileCompletenessPct = (byte)(infoScore + naicsScore + regionScore + docScore + webScore);

        // Check Verified Badge eligibility
        var hasCoi    = sp.Documents.Any(d => d.DocType == "COI"  && d.ScanStatus == "CLEAN");
        var hasW9     = sp.Documents.Any(d => d.DocType == "W9"   && d.ScanStatus == "CLEAN");
        var hasBid    = await db.Bids.AnyAsync(b => b.SupplierId == supplierId && b.Status == "SUBMITTED");

        if (sp.ProfileCompletenessPct >= 85 && hasCoi && hasW9 && hasBid
            && sp.VerifiedBadgeStatus == "NOT_APPLIED")
        {
            // Auto-eligible — badge granted on manual application
            sp.VerifiedBadgeStatus = "NOT_APPLIED"; // Supplier must apply
        }

        await db.SaveChangesAsync();
    }

    public async Task<List<SupplierDirectoryItemDto>> GetDirectoryAsync(
        Guid tenantId, SupplierDirectoryFilter filter)
    {
        var query = db.SupplierProfiles
            .Include(s => s.NaicsCodes)
            .Include(s => s.Regions)
            .Where(s => s.IsActive)
            .AsQueryable();

        if (!string.IsNullOrEmpty(filter.Search))
            query = query.Where(s => s.CompanyName.Contains(filter.Search));

        if (!string.IsNullOrEmpty(filter.NaicsCode))
            query = query.Where(s => s.NaicsCodes.Any(n => n.NaicsCode == filter.NaicsCode));

        if (!string.IsNullOrEmpty(filter.Region))
            query = query.Where(s => s.Regions.Any(r => r.RegionCode == filter.Region));

        if (filter.VerifiedOnly == true)
            query = query.Where(s => s.VerifiedBadgeStatus == "ACTIVE");

        var tenantContexts = await db.SupplierTenantContexts
            .Where(c => c.TenantId == tenantId)
            .ToDictionaryAsync(c => c.SupplierId);

        if (filter.PreferredOnly == true)
        {
            var preferredIds = tenantContexts.Where(tc => tc.Value.IsPreferred)
                .Select(tc => tc.Key).ToHashSet();
            query = query.Where(s => preferredIds.Contains(s.Id));
        }

        var suppliers = await query
            .Skip((filter.Page - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .ToListAsync();

        var bidStats = await db.Bids
            .Where(b => b.TenantId == tenantId && b.Status != "WITHDRAWN")
            .GroupBy(b => b.SupplierId)
            .Select(g => new {
                SupplierId = g.Key,
                TotalBids  = g.Count(),
                TotalAwards= g.Count(b => b.Status == "AWARDED"),
                AvgScore   = g.Average(b => (decimal?)b.BidStrengthScore)
            }).ToDictionaryAsync(g => g.SupplierId);

        return suppliers.Select(s => {
            var ctx  = tenantContexts.GetValueOrDefault(s.Id);
            var stat = bidStats.GetValueOrDefault(s.Id);
            return new SupplierDirectoryItemDto {
                Id                  = s.Id,
                CompanyName         = s.CompanyName,
                VerifiedBadgeStatus = s.VerifiedBadgeStatus,
                IsPreferred         = ctx?.IsPreferred ?? false,
                IsBlocked           = ctx?.IsBlocked   ?? false,
                Nmsdc               = s.Nmsdc,
                SubscriptionTier    = s.SubscriptionTier,
                NaicsCodes          = s.NaicsCodes.Select(n => n.NaicsCode).ToList(),
                Regions             = s.Regions.Select(r => r.RegionCode).ToList(),
                TotalBids           = stat?.TotalBids   ?? 0,
                TotalAwards         = stat?.TotalAwards  ?? 0,
                WinRate             = stat?.TotalBids > 0
                    ? Math.Round((decimal)stat.TotalAwards / stat.TotalBids * 100, 1) : null,
                AvgBidScore         = stat?.AvgScore is null ? null : Math.Round(stat.AvgScore.Value, 1),
                MemberSince         = s.CreatedAt
            };
        }).ToList();
    }

    public async Task SetPreferredAsync(Guid supplierId, Guid tenantId, bool isPreferred)
    {
        var ctx = await db.SupplierTenantContexts
            .FirstOrDefaultAsync(c => c.SupplierId == supplierId && c.TenantId == tenantId);

        if (ctx is null)
        {
            db.SupplierTenantContexts.Add(new SupplierTenantContext {
                SupplierId = supplierId, TenantId = tenantId, IsPreferred = isPreferred
            });
        }
        else ctx.IsPreferred = isPreferred;

        await db.SaveChangesAsync();
    }

    public async Task SetBlockedAsync(Guid supplierId, Guid tenantId, bool isBlocked)
    {
        var ctx = await db.SupplierTenantContexts
            .FirstOrDefaultAsync(c => c.SupplierId == supplierId && c.TenantId == tenantId);

        if (ctx is null)
        {
            db.SupplierTenantContexts.Add(new SupplierTenantContext {
                SupplierId = supplierId, TenantId = tenantId, IsBlocked = isBlocked
            });
        }
        else ctx.IsBlocked = isBlocked;

        await db.SaveChangesAsync();
    }

    private static SupplierProfileDto MapDto(SupplierProfile s) => new() {
        Id                     = s.Id,
        CompanyName            = s.CompanyName,
        Description            = s.Description,
        Website                = s.Website,
        YearFounded            = s.YearFounded,
        CompanySize            = s.CompanySize,
        AnnualRevenueRange     = s.AnnualRevenueRange,
        SubscriptionTier       = s.SubscriptionTier,
        ProfileCompletenessPct = s.ProfileCompletenessPct,
        VerifiedBadgeStatus    = s.VerifiedBadgeStatus,
        Nmsdc                  = s.Nmsdc,
        NaicsCodes             = s.NaicsCodes.Select(n => n.NaicsCode).ToList(),
        Regions                = s.Regions.Select(r => r.RegionCode).ToList(),
        Documents              = s.Documents.Select(d => new SupplierDocDto {
            Id = d.Id, DocType = d.DocType, DisplayName = d.DisplayName,
            ScanStatus = d.ScanStatus, ExpiresAt = d.ExpiresAt, UploadedAt = d.UploadedAt
        }).ToList()
    };
}

// MARKETPLACE SERVICE
public interface IMarketplaceService
{
    Task<(List<OpportunityDto> Items, int Total)> GetOpportunitiesAsync(
        Guid? supplierId, MarketplaceFilter filter);
    Task<OpportunityDto?> GetOpportunityDetailAsync(Guid rfxId, Guid? supplierId);
    Task AddToWatchlistAsync(Guid rfxId, Guid supplierId);
    Task RemoveFromWatchlistAsync(Guid rfxId, Guid supplierId);
    Task<List<WatchlistItemDto>> GetWatchlistAsync(Guid supplierId);
}

public class MarketplaceService(RfxDbContext db) : IMarketplaceService
{
    private static readonly HashSet<string> ActiveStatuses =
        ["PUBLISHED", "QA_OPEN", "QA_CLOSED"];

    public async Task<(List<OpportunityDto> Items, int Total)> GetOpportunitiesAsync(
        Guid? supplierId, MarketplaceFilter filter)
    {
        var supplier = supplierId.HasValue
            ? await db.SupplierProfiles
                .Include(s => s.NaicsCodes)
                .Include(s => s.Regions)
                .FirstOrDefaultAsync(s => s.Id == supplierId)
            : null;

        var query = db.RfxEvents
            .Where(r => ActiveStatuses.Contains(r.Status) && r.IsPublicBidBoard)
            .AsQueryable();

        if (!string.IsNullOrEmpty(filter.RfxType))
            query = query.Where(r => r.RfxType == filter.RfxType);
        if (!string.IsNullOrEmpty(filter.Search))
            query = query.Where(r => r.Title.Contains(filter.Search));

        var total = await query.CountAsync();

        var rfxList = await query
            .Include(r => r.NaicsCodes)
            .Include(r => r.Regions)
            .OrderByDescending(r => r.PublishedAt)
            .Skip((filter.Page - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .ToListAsync();

        // Load matches and watchlist for this supplier
        Dictionary<Guid, SupplierRfxMatch> matches = [];
        HashSet<Guid> watchlisted = [];
        HashSet<Guid> existingBids = [];

        if (supplierId.HasValue)
        {
            var rfxIds = rfxList.Select(r => r.Id).ToList();

            matches = await db.SupplierRfxMatches
                .Where(m => m.SupplierId == supplierId && rfxIds.Contains(m.RfxId))
                .ToDictionaryAsync(m => m.RfxId);

            watchlisted = (await db.Watchlists
                .Where(w => w.SupplierId == supplierId && rfxIds.Contains(w.RfxId))
                .Select(w => w.RfxId).ToListAsync()).ToHashSet();

            existingBids = (await db.Bids
                .Where(b => b.SupplierId == supplierId && rfxIds.Contains(b.RfxId))
                .Select(b => b.RfxId).ToListAsync()).ToHashSet();
        }

        var items = rfxList.Select(rfx => {
            var match      = matches.GetValueOrDefault(rfx.Id);
            var isRedacted = IsRedacted(supplier, rfx, match);

            return new OpportunityDto {
                Id                = rfx.Id,
                Title             = rfx.Title,
                ReferenceNumber   = rfx.ReferenceNumber,
                RfxType           = rfx.RfxType,
                Status            = rfx.Status,
                MatchLevel        = match?.MatchLevel,
                MatchScore        = supplier?.SubscriptionTier != "free_account"
                                    ? match?.MatchScore : null,
                SubmissionDeadline= rfx.SubmissionDeadline,
                NaicsCodes        = rfx.NaicsCodes.Select(n => n.NaicsCode).ToList(),
                ServiceRegions    = rfx.Regions.Select(r => r.RegionCode).ToList(),
                OnWatchlist       = watchlisted.Contains(rfx.Id),
                IsNew             = rfx.PublishedAt > DateTime.UtcNow.AddHours(-48),
                SubmittedBidCount = 0, // Loaded separately if needed
                IsRedacted        = isRedacted,
                EstimatedValueMin = isRedacted ? null : rfx.EstimatedValueMin,
                EstimatedValueMax = isRedacted ? null : rfx.EstimatedValueMax,
                ScopeOfWork       = isRedacted ? null : rfx.ScopeOfWork,
                ExistingBidId     = existingBids.Contains(rfx.Id)
                    ? db.Bids.Where(b => b.SupplierId == supplierId && b.RfxId == rfx.Id)
                             .Select(b => (Guid?)b.Id).FirstOrDefault()
                    : null
            };
        }).ToList();

        return (items, total);
    }

    public async Task<OpportunityDto?> GetOpportunityDetailAsync(Guid rfxId, Guid? supplierId)
    {
        var rfx = await db.RfxEvents
            .Include(r => r.NaicsCodes)
            .Include(r => r.Regions)
            .FirstOrDefaultAsync(r => r.Id == rfxId && ActiveStatuses.Contains(r.Status));
        if (rfx is null) return null;

        var supplier = supplierId.HasValue
            ? await db.SupplierProfiles
                .Include(s => s.NaicsCodes)
                .Include(s => s.Regions)
                .FirstOrDefaultAsync(s => s.Id == supplierId)
            : null;

        var match      = supplierId.HasValue
            ? await db.SupplierRfxMatches
                .FirstOrDefaultAsync(m => m.RfxId == rfxId && m.SupplierId == supplierId)
            : null;
        var isRedacted = IsRedacted(supplier, rfx, match);
        var onWatchlist= supplierId.HasValue &&
            await db.Watchlists.AnyAsync(w => w.RfxId == rfxId && w.SupplierId == supplierId);

        Guid? existingBidId = supplierId.HasValue
            ? await db.Bids.Where(b => b.SupplierId == supplierId && b.RfxId == rfxId)
                           .Select(b => (Guid?)b.Id).FirstOrDefaultAsync()
            : null;

        return new OpportunityDto {
            Id                = rfx.Id,
            Title             = rfx.Title,
            ReferenceNumber   = rfx.ReferenceNumber,
            RfxType           = rfx.RfxType,
            Status            = rfx.Status,
            MatchLevel        = match?.MatchLevel,
            MatchScore        = supplier?.SubscriptionTier != "free_account" ? match?.MatchScore : null,
            SubmissionDeadline= rfx.SubmissionDeadline,
            NaicsCodes        = rfx.NaicsCodes.Select(n => n.NaicsCode).ToList(),
            ServiceRegions    = rfx.Regions.Select(r => r.RegionCode).ToList(),
            OnWatchlist       = onWatchlist,
            IsNew             = rfx.PublishedAt > DateTime.UtcNow.AddHours(-48),
            IsRedacted        = isRedacted,
            EstimatedValueMin = isRedacted ? null : rfx.EstimatedValueMin,
            EstimatedValueMax = isRedacted ? null : rfx.EstimatedValueMax,
            ScopeOfWork       = isRedacted ? null : rfx.ScopeOfWork,
            EvalCriteria      = isRedacted || string.IsNullOrEmpty(rfx.EvalCriteria) ? null
                : JsonSerializer.Deserialize<List<EvalCriterionDto>>(rfx.EvalCriteria),
            ExistingBidId     = existingBidId
        };
    }

    public async Task AddToWatchlistAsync(Guid rfxId, Guid supplierId)
    {
        if (!await db.Watchlists.AnyAsync(w => w.RfxId == rfxId && w.SupplierId == supplierId))
            db.Watchlists.Add(new Watchlist { RfxId = rfxId, SupplierId = supplierId });
        await db.SaveChangesAsync();
    }

    public async Task RemoveFromWatchlistAsync(Guid rfxId, Guid supplierId)
    {
        var item = await db.Watchlists
            .FirstOrDefaultAsync(w => w.RfxId == rfxId && w.SupplierId == supplierId);
        if (item is not null) db.Watchlists.Remove(item);
        await db.SaveChangesAsync();
    }

    public async Task<List<WatchlistItemDto>> GetWatchlistAsync(Guid supplierId)
    {
        // Load watchlist entries then join to RFX events in memory
        // Cannot use Include on scalar Guid — must join on key
        var watchlistRfxIds = await db.Watchlists
            .Where(w => w.SupplierId == supplierId)
            .Select(w => new { w.RfxId, w.SavedAt })
            .ToListAsync();

        if (!watchlistRfxIds.Any()) return [];

        var ids  = watchlistRfxIds.Select(w => w.RfxId).ToList();
        var rfxs = await db.RfxEvents
            .Include(r => r.NaicsCodes)
            .Include(r => r.Regions)
            .Where(r => ids.Contains(r.Id))
            .ToListAsync();

        return watchlistRfxIds
            .Join(rfxs, w => w.RfxId, r => r.Id, (w, r) => new WatchlistItemDto {
                RfxId      = r.Id,
                Title      = r.Title,
                RfxType    = r.RfxType,
                MatchLevel = null, // populated separately by match service if needed
                Deadline   = r.SubmissionDeadline,
                SavedAt    = w.SavedAt,
                NaicsCodes = r.NaicsCodes.Select(n => n.NaicsCode).ToList(),
                Regions    = r.Regions.Select(rg => rg.RegionCode).ToList()
            }).ToList();
    }

    private static bool IsRedacted(SupplierProfile? supplier, RfxEvent rfx,
        SupplierRfxMatch? match)
    {
        if (supplier is null) return true;

        // Invited suppliers always have full access
        // (checked separately via invitation table in production)

        // National subscribers: always full access
        if (supplier.SubscriptionTier == "national") return false;

        // Regional: check if RFX region overlaps subscribed regions
        if (supplier.SubscriptionTier == "regional")
        {
            var subRegions = string.IsNullOrEmpty(supplier.SubscriptionRegions)
                ? new HashSet<string>()
                : JsonSerializer.Deserialize<List<string>>(supplier.SubscriptionRegions)!.ToHashSet();
            var rfxRegions = rfx.Regions.Select(r => r.RegionCode).ToHashSet();
            return !subRegions.Overlaps(rfxRegions);
        }

        // Free account: always redacted
        return true;
    }
}

// NOTIFICATION SERVICE
public interface INotificationService
{
    Task SendMatchAlertAsync(Guid supplierId, Guid rfxId, string level, int score);
    Task SendBidSubmittedAsync(Guid tenantId, Guid rfxId, Guid supplierId);
    Task SendQaAnswerPublishedAsync(Guid rfxId);
    Task SendDeadlineRemindersAsync(Guid rfxId, bool includeWatchlist);
    Task NotifyAwardAsync(Guid rfxId, Guid winningSupplierId);
    Task NotifyRfxCancelledAsync(Guid rfxId);
    Task NotifyEvaluationCompleteAsync(Guid rfxId, Guid tenantId);
    Task SendDocumentScanFailedAsync(Guid supplierId, string docName);
    Task<List<NotificationDto>> GetUserNotificationsAsync(Guid userId, bool unreadOnly, int page);
    Task MarkReadAsync(Guid notificationId, Guid userId);
    Task MarkAllReadAsync(Guid userId);
}

public class NotificationService(
    RfxDbContext  db,
    IEmailService        email) : INotificationService
{
    public async Task SendMatchAlertAsync(Guid supplierId, Guid rfxId, string level, int score)
    {
        var rfx  = await db.RfxEvents.FindAsync(rfxId);
        var user = await db.Users.FirstOrDefaultAsync(u => u.SupplierId == supplierId);
        if (rfx is null || user is null) return;

        var prefs = await GetPrefsAsync(user.Id, "MATCH_ALERT");

        if (prefs.InApp)
            await CreateAsync(user.Id, supplierId, null, rfxId, "MATCH_ALERT",
                $"NEW {level} MATCH: {rfx.Title}",
                $"{score}% match score · Deadline {rfx.SubmissionDeadline:MMM d, yyyy}",
                $"/marketplace/{rfxId}");

        if (prefs.Email && !string.IsNullOrEmpty(user.Email))
            _ = email.SendMatchAlertAsync(user.Email, rfx.Title, level, score,
                    rfx.SubmissionDeadline, rfxId);
    }

    public async Task SendBidSubmittedAsync(Guid tenantId, Guid rfxId, Guid supplierId)
    {
        var rfx      = await db.RfxEvents.FindAsync(rfxId);
        var supplier = await db.SupplierProfiles.FindAsync(supplierId);
        if (rfx is null || supplier is null) return;

        // Notify tenant admin
        var admins = await db.Users
            .Where(u => u.TenantId == tenantId && u.Role == "tenant_admin")
            .ToListAsync();

        foreach (var admin in admins)
            await CreateAsync(admin.Id, null, tenantId, rfxId, "BID_SUBMITTED",
                $"New bid received — {rfx.Title}",
                $"{supplier.CompanyName} submitted a bid response.",
                $"/rfx/{rfxId}/submissions");

        // Confirm to supplier
        var supUser = await db.Users.FirstOrDefaultAsync(u => u.SupplierId == supplierId);
        if (supUser is not null)
            await CreateAsync(supUser.Id, supplierId, null, rfxId, "BID_SUBMITTED",
                $"Bid Submitted — {rfx.Title}",
                "Your bid response has been submitted successfully.",
                $"/bids");
    }

    public async Task SendQaAnswerPublishedAsync(Guid rfxId)
    {
        // Notify all suppliers with bids or invitations on this RFX
        var supplierIds = await db.Bids
            .Where(b => b.RfxId == rfxId && b.Status != "WITHDRAWN")
            .Select(b => b.SupplierId)
            .Distinct().ToListAsync();

        var rfx = await db.RfxEvents.FindAsync(rfxId);
        foreach (var supId in supplierIds)
        {
            var user = await db.Users.FirstOrDefaultAsync(u => u.SupplierId == supId);
            if (user is null) continue;
            var prefs = await GetPrefsAsync(user.Id, "QA_ANSWER");
            if (!prefs.InApp) continue;

            await CreateAsync(user.Id, supId, null, rfxId, "QA_ANSWER",
                $"Q&A Answer Published — {rfx?.Title}",
                "An official answer has been published on a Q&A question.",
                $"/marketplace/{rfxId}");
        }
    }

    public async Task SendDeadlineRemindersAsync(Guid rfxId, bool includeWatchlist)
    {
        var rfx = await db.RfxEvents.FindAsync(rfxId);
        if (rfx is null) return;

        // Suppliers with draft bids
        var draftSupplierIds = await db.Bids
            .Where(b => b.RfxId == rfxId && (b.Status == "DRAFT" || b.Status == "STARTED"))
            .Select(b => b.SupplierId).ToListAsync();

        // Invited but not started
        var invitedIds = await db.Invitations
            .Where(i => i.RfxId == rfxId && i.Status == "INVITED")
            .Select(i => i.SupplierId).ToListAsync();

        var allIds = draftSupplierIds.Union(invitedIds).Distinct();

        if (includeWatchlist)
        {
            var watchlistIds = await db.Watchlists
                .Where(w => w.RfxId == rfxId)
                .Select(w => w.SupplierId).ToListAsync();
            allIds = allIds.Union(watchlistIds).Distinct();
        }

        foreach (var supId in allIds)
        {
            var user = await db.Users.FirstOrDefaultAsync(u => u.SupplierId == supId);
            if (user is null) continue;
            await CreateAsync(user.Id, supId, null, rfxId, "DEADLINE_REMINDER",
                $"Deadline Reminder — {rfx.Title}",
                $"Submission closes {rfx.SubmissionDeadline:MMM d, yyyy 'at' HH:mm UTC}",
                $"/marketplace/{rfxId}");
        }
    }

    public async Task NotifyAwardAsync(Guid rfxId, Guid winningSupplierId)
    {
        var rfx = await db.RfxEvents.FindAsync(rfxId);
        var bids = await db.Bids
            .Where(b => b.RfxId == rfxId && b.Status != "WITHDRAWN")
            .ToListAsync();

        foreach (var bid in bids)
        {
            var user = await db.Users.FirstOrDefaultAsync(u => u.SupplierId == bid.SupplierId);
            if (user is null) continue;

            await CreateAsync(user.Id, bid.SupplierId, null, rfxId, "AWARD_NOTIFICATION",
                $"Award Decision — {rfx?.Title}",
                bid.SupplierId == winningSupplierId
                    ? "Congratulations! You have been awarded this contract."
                    : "The contract has been awarded. View your debrief for feedback.",
                $"/bids");
        }
    }

    public async Task NotifyRfxCancelledAsync(Guid rfxId)
    {
        var rfx = await db.RfxEvents.FindAsync(rfxId);
        var bids = await db.Bids.Where(b => b.RfxId == rfxId).Select(b => b.SupplierId)
            .Union(db.Invitations.Where(i => i.RfxId == rfxId).Select(i => i.SupplierId))
            .Distinct().ToListAsync();

        foreach (var supId in bids)
        {
            var user = await db.Users.FirstOrDefaultAsync(u => u.SupplierId == supId);
            if (user is null) continue;
            await CreateAsync(user.Id, supId, null, rfxId, "AWARD_NOTIFICATION",
                $"RFX Cancelled — {rfx?.Title}",
                "This RFX has been cancelled by the buyer.",
                $"/marketplace");
        }
    }

    public async Task NotifyEvaluationCompleteAsync(Guid rfxId, Guid tenantId)
    {
        var rfx    = await db.RfxEvents.FindAsync(rfxId);
        var admins = await db.Users
            .Where(u => u.TenantId == tenantId && u.Role == "tenant_admin")
            .ToListAsync();

        foreach (var admin in admins)
            await CreateAsync(admin.Id, null, tenantId, rfxId, "BID_SUBMITTED",
                $"Evaluation Complete — {rfx?.Title}",
                "All evaluators have submitted scores. Rankings are now available.",
                $"/rfx/{rfxId}/evaluation");
    }

    public async Task SendDocumentScanFailedAsync(Guid supplierId, string docName)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.SupplierId == supplierId);
        if (user is null) return;
        await CreateAsync(user.Id, supplierId, null, null, "DOCUMENT_EXPIRING",
            "Document scan failed",
            $"'{docName}' was flagged by our security scan. Please upload a clean version.",
            "/profile");
    }

    public async Task<List<NotificationDto>> GetUserNotificationsAsync(
        Guid userId, bool unreadOnly, int page)
    {
        var query = db.Notifications.Where(n => n.UserId == userId);
        if (unreadOnly) query = query.Where(n => !n.IsRead);

        return await query
            .OrderByDescending(n => n.CreatedAt)
            .Skip((page - 1) * 50).Take(50)
            .Select(n => new NotificationDto {
                Id               = n.Id,
                NotificationType = n.NotificationType,
                Title            = n.Title,
                Message          = n.Message,
                ActionUrl        = n.ActionUrl,
                IsRead           = n.IsRead,
                CreatedAt        = n.CreatedAt
            }).ToListAsync();
    }

    public async Task MarkReadAsync(Guid notificationId, Guid userId)
    {
        var n = await db.Notifications.FirstOrDefaultAsync(
            n => n.Id == notificationId && n.UserId == userId);
        if (n is null) return;
        n.IsRead = true; n.ReadAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task MarkAllReadAsync(Guid userId)
    {
        await db.Notifications
            .Where(n => n.UserId == userId && !n.IsRead)
            .ExecuteUpdateAsync(s => s
                .SetProperty(n => n.IsRead, true)
                .SetProperty(n => n.ReadAt, DateTime.UtcNow));
    }

    private async Task CreateAsync(Guid userId, Guid? supplierId, Guid? tenantId,
        Guid? rfxId, string type, string title, string message, string? url)
    {
        db.Notifications.Add(new Notification {
            UserId           = userId,
            SupplierId       = supplierId,
            TenantId         = tenantId,
            RfxId            = rfxId,
            NotificationType = type,
            Title            = title,
            Message          = message,
            ActionUrl        = url
        });
        await db.SaveChangesAsync();
    }

    private async Task<(bool InApp, bool Email)> GetPrefsAsync(Guid userId, string type)
    {
        var pref = await db.NotificationPreferences
            .FirstOrDefaultAsync(p => p.UserId == userId && p.NotificationType == type);
        return pref is null ? (true, true) : (pref.InApp, pref.Email);
    }
}

// ANALYTICS SERVICE
public interface IAnalyticsService
{
    Task<AnalyticsSummaryDto> GetBuyerSummaryAsync(Guid tenantId, string period);
    Task<AnalyticsSummaryDto> GetSupplierSummaryAsync(Guid supplierId, string period);
    Task ComputeBuyerMeasuresAsync(Guid tenantId, DateOnly periodMonth, CancellationToken ct);
    Task ComputeSupplierMeasuresAsync(Guid supplierId, DateOnly periodMonth, CancellationToken ct);
}

public class AnalyticsService(
    RfxDbContext        db,
    IDistributedCache           cache,
    ILogger<AnalyticsService>   logger) : IAnalyticsService
{
    // Caching is a performance optimization, not a correctness requirement — if
    // Redis is unreachable (e.g. not running in local dev), fall back to computing
    // the summary live rather than 500ing the whole request.
    private async Task<string?> TryGetCacheAsync(string key)
    {
        try   { return await cache.GetStringAsync(key); }
        catch (Exception ex) {
            logger.LogWarning(ex, "Cache read failed for {Key}; falling back to live computation", key);
            return null;
        }
    }

    private async Task TrySetCacheAsync(string key, string value, DistributedCacheEntryOptions options)
    {
        try   { await cache.SetStringAsync(key, value, options); }
        catch (Exception ex) {
            logger.LogWarning(ex, "Cache write failed for {Key}", key);
        }
    }

    public async Task<AnalyticsSummaryDto> GetBuyerSummaryAsync(Guid tenantId, string period)
    {
        var cacheKey = $"analytics:buyer:{tenantId}:{period}";
        var cached   = await TryGetCacheAsync(cacheKey);
        if (cached is not null)
            return JsonSerializer.Deserialize<AnalyticsSummaryDto>(cached)!;

        var (from, to) = ParsePeriod(period);

        // Load pre-computed rollups + compute live fallback
        var rollups = await db.MonthlyRollups
            .Where(r => r.EntityType == "tenant" && r.EntityId == tenantId
                     && r.PeriodMonth >= DateOnly.FromDateTime(from))
            .ToListAsync();

        var measures = BuyerMeasureKeys.Select(key => new MeasureDto {
            Key         = key,
            Label       = BuyerMeasureLabels[key],
            Value       = rollups.Where(r => r.MeasureKey == key)
                              .OrderByDescending(r => r.PeriodMonth)
                              .FirstOrDefault()?.MeasureValue,
            StatusLabel = "Calculating",
            StatusLevel = "ON_TARGET"
        }).ToList();

        var northStar = measures.FirstOrDefault(m => m.Key == "B-02");

        var result = new AnalyticsSummaryDto {
            Period      = period,
            NorthStar   = northStar?.Value ?? 0,
            NorthStarKey= "B-02",
            Measures    = measures,
            Insights    = await GenerateBuyerInsightsAsync(tenantId)
        };

        await TrySetCacheAsync(cacheKey, JsonSerializer.Serialize(result),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60) });

        return result;
    }

    public async Task<AnalyticsSummaryDto> GetSupplierSummaryAsync(Guid supplierId, string period)
    {
        var cacheKey = $"analytics:supplier:{supplierId}:{period}";
        var cached   = await TryGetCacheAsync(cacheKey);
        if (cached is not null)
            return JsonSerializer.Deserialize<AnalyticsSummaryDto>(cached)!;

        var rollups = await db.MonthlyRollups
            .Where(r => r.EntityType == "supplier" && r.EntityId == supplierId)
            .ToListAsync();

        var measures = SupplierMeasureKeys.Select(key => new MeasureDto {
            Key         = key,
            Label       = SupplierMeasureLabels[key],
            Value       = rollups.Where(r => r.MeasureKey == key)
                              .OrderByDescending(r => r.PeriodMonth)
                              .FirstOrDefault()?.MeasureValue,
            StatusLabel = "Calculating",
            StatusLevel = "ON_TARGET"
        }).ToList();

        var northStar = measures.FirstOrDefault(m => m.Key == "S-02");

        var result = new AnalyticsSummaryDto {
            Period      = period,
            NorthStar   = northStar?.Value ?? 0,
            NorthStarKey= "S-02",
            Measures    = measures,
            Insights    = []
        };

        await TrySetCacheAsync(cacheKey, JsonSerializer.Serialize(result),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60) });

        return result;
    }

    public async Task ComputeBuyerMeasuresAsync(Guid tenantId, DateOnly periodMonth, CancellationToken ct)
    {
        var from = periodMonth.ToDateTime(TimeOnly.MinValue);
        var to   = from.AddMonths(1);

        var rfxEvents = await db.RfxEvents
            .Include(r => r.Bids)
            .Where(r => r.TenantId == tenantId && r.CreatedAt >= from && r.CreatedAt < to)
            .ToListAsync(ct);

        var measures = new Dictionary<string, decimal?> {
            ["B-01"] = rfxEvents.Where(r => r.AwardedAt.HasValue && r.PublishedAt.HasValue)
                           .Select(r => (decimal)(r.AwardedAt!.Value - r.PublishedAt!.Value).TotalDays)
                           .DefaultIfEmpty(0).Average(),
            ["B-02"] = rfxEvents.Any()
                ? (decimal)rfxEvents.Count(r => r.Bids.Count(b => b.Status != "WITHDRAWN") >= 3)
                    / rfxEvents.Count * 100 : null,
            ["B-03"] = null, // Computed from invitations separately
        };

        foreach (var (key, value) in measures)
        {
            var existing = await db.MonthlyRollups.FirstOrDefaultAsync(r =>
                r.EntityType == "tenant" && r.EntityId == tenantId &&
                r.MeasureKey == key && r.PeriodMonth == periodMonth, ct);

            if (existing is null)
                db.MonthlyRollups.Add(new MonthlyRollup {
                    EntityType   = "tenant", EntityId = tenantId,
                    MeasureKey   = key, MeasureValue = value, PeriodMonth = periodMonth
                });
            else
            {
                existing.MeasureValue = value;
                existing.ComputedAt   = DateTime.UtcNow;
            }
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task ComputeSupplierMeasuresAsync(Guid supplierId, DateOnly periodMonth,
        CancellationToken ct)
    {
        var from = periodMonth.ToDateTime(TimeOnly.MinValue);
        var to   = from.AddMonths(1);

        var bids = await db.Bids
            .Where(b => b.SupplierId == supplierId && b.CreatedAt >= from && b.CreatedAt < to)
            .ToListAsync(ct);

        var submitted = bids.Where(b => b.Status != "WITHDRAWN").ToList();
        var awarded   = bids.Count(b => b.Status == "AWARDED");

        var measures = new Dictionary<string, decimal?> {
            ["S-01"] = submitted.Count,
            ["S-02"] = submitted.Any()
                ? Math.Round((decimal)awarded / submitted.Count * 100, 1) : null,
            ["S-05"] = submitted.Any()
                ? submitted.Average(b => b.BidStrengthScore) : null,
        };

        foreach (var (key, value) in measures)
        {
            var existing = await db.MonthlyRollups.FirstOrDefaultAsync(r =>
                r.EntityType == "supplier" && r.EntityId == supplierId &&
                r.MeasureKey == key && r.PeriodMonth == periodMonth, ct);

            if (existing is null)
                db.MonthlyRollups.Add(new MonthlyRollup {
                    EntityType   = "supplier", EntityId = supplierId,
                    MeasureKey   = key, MeasureValue = value, PeriodMonth = periodMonth
                });
            else
            {
                existing.MeasureValue = value;
                existing.ComputedAt   = DateTime.UtcNow;
            }
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task<List<InsightDto>> GenerateBuyerInsightsAsync(Guid tenantId)
    {
        var insights = new List<InsightDto>();

        // B-02 check: any RFX with < 3 bids closing soon
        var urgentRfx = await db.RfxEvents
            .Where(r => r.TenantId == tenantId && r.Status == "PUBLISHED"
                     && r.SubmissionDeadline < DateTime.UtcNow.AddDays(7))
            .Select(r => new { r.Id, BidCount = r.Bids.Count(b => b.Status != "WITHDRAWN") })
            .Where(r => r.BidCount < 3)
            .CountAsync();

        if (urgentRfx > 0)
            insights.Add(new InsightDto {
                Title      = "ACTION REQUIRED",
                Description= $"{urgentRfx} active RFX event(s) have fewer than 3 bids and close within 7 days.",
                Severity   = "ACTION",
                ActionUrl  = "/rfx"
            });

        return insights;
    }

    private static (DateTime From, DateTime To) ParsePeriod(string period) => period switch {
        "1m"  => (DateTime.UtcNow.AddMonths(-1),  DateTime.UtcNow),
        "3m"  => (DateTime.UtcNow.AddMonths(-3),  DateTime.UtcNow),
        "6m"  => (DateTime.UtcNow.AddMonths(-6),  DateTime.UtcNow),
        "ytd" => (new DateTime(DateTime.UtcNow.Year, 1, 1), DateTime.UtcNow),
        _     => (DateTime.UtcNow.AddMonths(-12), DateTime.UtcNow)
    };

    private static readonly string[] BuyerMeasureKeys = [
        "B-01","B-02","B-03","B-04","B-05","B-06","B-07","B-08",
        "B-09","B-10","B-11","B-12","B-13","B-14","B-15","B-16",
        "B-17","B-18","B-19","B-20","B-21","B-22","B-23"
    ];

    private static readonly string[] SupplierMeasureKeys = [
        "S-01","S-02","S-03","S-04","S-05","S-06","S-07","S-08",
        "S-09","S-10","S-11","S-12","S-13","S-14","S-15","S-16",
        "S-17","S-18","S-19","S-20","S-21","S-22","S-23"
    ];

    private static readonly Dictionary<string, string> BuyerMeasureLabels = new() {
        ["B-01"]="RFX Cycle Time Avg",["B-02"]="Competitive Bid Rate ★",
        ["B-03"]="Supplier Response Rate",["B-04"]="Bid Quality Average",
        ["B-05"]="Time to First Bid",["B-06"]="Evaluation Cycle Time",
        ["B-07"]="Q&A Participation Rate",["B-08"]="On-Time Submission Rate",
        ["B-09"]="Supplier Inclusion Rate",["B-10"]="Bid Quality by Type",
        ["B-11"]="Repeat Supplier Rate",["B-12"]="Template Utilization Rate",
        ["B-13"]="Addendum Rate",["B-14"]="RFX Cancellation Rate",
        ["B-15"]="Diverse Spend Rate",["B-16"]="Geographic Distribution",
        ["B-17"]="New Supplier Discovery Rate",["B-18"]="DocuSign Completion Rate",
        ["B-19"]="Bid-to-Award Ratio",["B-20"]="HHI Concentration Risk",
        ["B-21"]="RFX Publication Velocity",["B-22"]="Evaluator Participation Rate",
        ["B-23"]="Supplier Retention Rate"
    };

    private static readonly Dictionary<string, string> SupplierMeasureLabels = new() {
        ["S-01"]="Bids Submitted",["S-02"]="Win Rate ★",
        ["S-03"]="Opportunities Viewed",["S-04"]="Watchlist Saves",
        ["S-05"]="Avg Bid Strength Score",["S-06"]="Deadline Met Rate",
        ["S-07"]="Avg Match Score",["S-08"]="Subscription ROI",
        ["S-09"]="Profile Completeness Trend",["S-10"]="Document Vault Completeness",
        ["S-11"]="Match Alert Click Rate",["S-12"]="Bid Draft-to-Submit Rate",
        ["S-13"]="Q&A Participation Rate",["S-14"]="Bid Strength Improvement",
        ["S-15"]="Days to First Bid",["S-16"]="Regional Coverage",
        ["S-17"]="NAICS Coverage Score",["S-18"]="Debrief Engagement Rate",
        ["S-19"]="Team Activity Rate",["S-20"]="Watchlist Conversion Rate",
        ["S-21"]="Bid Withdrawal Rate",["S-22"]="Verified Badge Age",
        ["S-23"]="Competitive Positioning"
    };
}
