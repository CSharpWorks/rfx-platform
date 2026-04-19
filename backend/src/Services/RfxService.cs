using Microsoft.EntityFrameworkCore;
using Rfx.Api.Data;
using Rfx.Api.DTOs;
using Rfx.Api.Entities;
using System.Text.Json;

namespace Rfx.Api.Services;

public interface IRfxService
{
    Task<RfxListResult>    GetAllAsync(Guid tenantId, RfxListFilter filter);
    Task<RfxDetailDto?>    GetByIdAsync(Guid rfxId, Guid tenantId);
    Task<RfxDetailDto>     CreateAsync(Guid tenantId, Guid userId, CreateRfxRequest req);
    Task<RfxDetailDto>     UpdateAsync(Guid rfxId, Guid tenantId, UpdateRfxRequest req);
    Task<RfxDetailDto>     PublishAsync(Guid rfxId, Guid tenantId, Guid userId);
    Task<RfxDetailDto>     OpenQaAsync(Guid rfxId, Guid tenantId, Guid userId);
    Task<RfxDetailDto>     CloseQaAsync(Guid rfxId, Guid tenantId, Guid userId);
    Task<RfxDetailDto>     MoveToEvaluationAsync(Guid rfxId, Guid tenantId, Guid userId);
    Task<RfxDetailDto>     CancelAsync(Guid rfxId, Guid tenantId, Guid userId, string reason);
    Task<string>           GenerateReferenceNumberAsync(Guid tenantId, string rfxType);
}

public class RfxService(
    RfxDbContext    db,
    INotificationService    notifications,
    IWebhookService         webhooks,
    IMatchingService        matching,
    IAiService              ai,
    ILogger<RfxService>     logger) : IRfxService
{
    // ── GET ALL ───────────────────────────────────────────────────────────────
    public async Task<RfxListResult> GetAllAsync(Guid tenantId, RfxListFilter filter)
    {
        var query = db.RfxEvents
            .Where(r => r.TenantId == tenantId)
            .AsQueryable();

        if (!string.IsNullOrEmpty(filter.Status))
            query = query.Where(r => r.Status == filter.Status);

        if (!string.IsNullOrEmpty(filter.RfxType))
            query = query.Where(r => r.RfxType == filter.RfxType);

        if (!string.IsNullOrEmpty(filter.Search))
            query = query.Where(r => r.Title.Contains(filter.Search) ||
                                     r.ReferenceNumber.Contains(filter.Search));

        var total = await query.CountAsync();

        var items = await query
            .OrderByDescending(r => r.CreatedAt)
            .Skip((filter.Page - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .Select(r => new RfxSummaryDto {
                Id              = r.Id,
                ReferenceNumber = r.ReferenceNumber,
                Title           = r.Title,
                RfxType         = r.RfxType,
                Status          = r.Status,
                SubmissionDeadline = r.SubmissionDeadline,
                EstimatedValueMin  = r.EstimatedValueMin,
                EstimatedValueMax  = r.EstimatedValueMax,
                BidCount        = r.Bids.Count(b => b.Status != "WITHDRAWN"),
                InvitedCount    = r.Invitations.Count,
                PublishedAt     = r.PublishedAt,
                NaicsCodes      = r.NaicsCodes.Select(n => n.NaicsCode).ToList(),
                Regions         = r.Regions.Select(rg => rg.RegionCode).ToList()
            })
            .ToListAsync();

        return new RfxListResult { Items = items, Total = total };
    }

    // ── GET BY ID ─────────────────────────────────────────────────────────────
    public async Task<RfxDetailDto?> GetByIdAsync(Guid rfxId, Guid tenantId)
    {
        var rfx = await db.RfxEvents
            .Include(r => r.NaicsCodes)
            .Include(r => r.Regions)
            .Include(r => r.Bids.Where(b => b.Status != "WITHDRAWN"))
            .Include(r => r.Evaluators)
            .Include(r => r.Questions)
            .Where(r => r.Id == rfxId && r.TenantId == tenantId)
            .FirstOrDefaultAsync();

        return rfx is null ? null : MapToDetail(rfx);
    }

    // ── CREATE ────────────────────────────────────────────────────────────────
    public async Task<RfxDetailDto> CreateAsync(Guid tenantId, Guid userId, CreateRfxRequest req)
    {
        var rfx = new RfxEvent {
            TenantId        = tenantId,
            CreatedByUserId = userId,
            ReferenceNumber = await GenerateReferenceNumberAsync(tenantId, req.RfxType),
            Title           = req.Title.Trim(),
            RfxType         = req.RfxType,
            Status          = "DRAFT"
        };

        await ValidateNaicsAndRegionsAsync(req.NaicsCodes, req.Regions);

        db.RfxEvents.Add(rfx);

        if (req.NaicsCodes?.Any() == true)
            db.RfxNaics.AddRange(req.NaicsCodes.Select(c => new RfxNaics {
                RfxId = rfx.Id, NaicsCode = c
            }));

        if (req.Regions?.Any() == true)
            db.RfxRegions.AddRange(req.Regions.Select(r => new RfxRegion {
                RfxId = rfx.Id, RegionCode = r
            }));

        db.RfxStatusHistories.Add(new RfxStatusHistory {
            RfxId    = rfx.Id,
            ToStatus = "DRAFT",
            ActorId  = userId
        });

        await db.SaveChangesAsync();
        return (await GetByIdAsync(rfx.Id, tenantId))!;
    }

    // ── UPDATE ────────────────────────────────────────────────────────────────
    public async Task<RfxDetailDto> UpdateAsync(Guid rfxId, Guid tenantId, UpdateRfxRequest req)
    {
        var rfx = await db.RfxEvents
            .Include(r => r.NaicsCodes)
            .Include(r => r.Regions)
            .Where(r => r.Id == rfxId && r.TenantId == tenantId && r.Status == "DRAFT")
            .FirstOrDefaultAsync()
            ?? throw new InvalidOperationException("RFX not found or not in DRAFT status.");

        if (req.Title         is not null) rfx.Title           = req.Title.Trim();
        if (req.ScopeOfWork   is not null) rfx.ScopeOfWork     = req.ScopeOfWork;
        if (req.EvalCriteria  is not null) rfx.EvalCriteria    = JsonSerializer.Serialize(req.EvalCriteria);
        if (req.RequiredDocuments is not null)
            rfx.RequiredDocuments = JsonSerializer.Serialize(req.RequiredDocuments);
        if (req.EstimatedValueMin is not null) rfx.EstimatedValueMin = req.EstimatedValueMin;
        if (req.EstimatedValueMax is not null) rfx.EstimatedValueMax = req.EstimatedValueMax;
        if (req.SubmissionDeadline is not null) rfx.SubmissionDeadline = req.SubmissionDeadline;
        if (req.QaCloseDeadline    is not null) rfx.QaCloseDeadline    = req.QaCloseDeadline;

        await ValidateNaicsAndRegionsAsync(req.NaicsCodes, req.Regions);

        if (req.NaicsCodes is not null)
        {
            db.RfxNaics.RemoveRange(rfx.NaicsCodes);
            db.RfxNaics.AddRange(req.NaicsCodes.Select(c => new RfxNaics {
                RfxId = rfxId, NaicsCode = c
            }));
        }

        if (req.Regions is not null)
        {
            db.RfxRegions.RemoveRange(rfx.Regions);
            db.RfxRegions.AddRange(req.Regions.Select(r => new RfxRegion {
                RfxId = rfxId, RegionCode = r
            }));
        }

        await db.SaveChangesAsync();
        return (await GetByIdAsync(rfxId, tenantId))!;
    }

    // Validates against real seeded reference data before attempting the save —
    // an unrecognized code otherwise only surfaces as an opaque FK violation
    // (FK_RfxNaics_Code / FK_RfxRegions_Region) 500 at SaveChangesAsync time.
    private async Task ValidateNaicsAndRegionsAsync(List<string>? naicsCodes, List<string>? regions)
    {
        if (naicsCodes?.Any() == true)
        {
            var valid   = await db.NaicsCodes
                .Where(n => naicsCodes.Contains(n.Code))
                .Select(n => n.Code)
                .ToListAsync();
            var invalid = naicsCodes.Except(valid).ToList();
            if (invalid.Count > 0)
                throw new RfxValidationException(
                    $"Unrecognized NAICS code(s): {string.Join(", ", invalid)}.");
        }

        if (regions?.Any() == true)
        {
            var valid   = await db.ServiceRegions
                .Where(r => regions.Contains(r.Code))
                .Select(r => r.Code)
                .ToListAsync();
            var invalid = regions.Except(valid).ToList();
            if (invalid.Count > 0)
                throw new RfxValidationException(
                    $"Unrecognized service region(s): {string.Join(", ", invalid)}.");
        }
    }

    // ── PUBLISH ───────────────────────────────────────────────────────────────
    public async Task<RfxDetailDto> PublishAsync(Guid rfxId, Guid tenantId, Guid userId)
    {
        var rfx = await db.RfxEvents
            .Include(r => r.NaicsCodes)
            .Include(r => r.Regions)
            .Where(r => r.Id == rfxId && r.TenantId == tenantId)
            .FirstOrDefaultAsync()
            ?? throw new InvalidOperationException("RFX not found.");

        ValidateForPublish(rfx);

        rfx.Status      = "PUBLISHED";
        rfx.PublishedAt = DateTime.UtcNow;
        rfx.NotificationSentFlags = JsonSerializer.Serialize(new {
            reminder_7d_sent  = false,
            reminder_3d_sent  = false,
            reminder_24h_sent = false
        });

        db.RfxStatusHistories.Add(new RfxStatusHistory {
            RfxId      = rfxId,
            FromStatus = "DRAFT",
            ToStatus   = "PUBLISHED",
            ActorId    = userId
        });

        // Update tenant setup flag
        var tenant = await db.Tenants.FindAsync(tenantId);
        if (tenant is not null && !tenant.FirstRfxReady)
        {
            tenant.FirstRfxReady     = true;
            tenant.SetupCompletionPct = CalculateSetupPct(tenant);
        }

        await db.SaveChangesAsync();

        // Match scoring + webhook dispatch use this same request-scoped DbContext,
        // so they must be awaited sequentially rather than fired via Task.Run/left
        // un-awaited: EF Core's DbContext isn't thread-safe, and running them
        // concurrently with the GetByIdAsync call below throws "a second operation
        // was started on this context instance". Failures are still logged and
        // swallowed so they don't fail the publish itself.
        try   { await matching.ScoreAllSuppliersForRfxAsync(rfxId); }
        catch (Exception ex) {
            logger.LogError(ex, "ScoreAllSuppliers failed for RFX {RfxId}", rfxId);
        }
        try   { await webhooks.DispatchAsync(tenantId, "rfx.published", new { rfxId, tenantId }); }
        catch (Exception ex) {
            logger.LogError(ex, "Webhook dispatch failed for RFX {RfxId}", rfxId);
        }

        logger.LogInformation("RFX {ReferenceNumber} published by {UserId}", rfx.ReferenceNumber, userId);
        return (await GetByIdAsync(rfxId, tenantId))!;
    }

    // ── OPEN Q&A ──────────────────────────────────────────────────────────────
    public async Task<RfxDetailDto> OpenQaAsync(Guid rfxId, Guid tenantId, Guid userId)
    {
        var rfx = await GetRfxOrThrowAsync(rfxId, tenantId, "PUBLISHED");
        rfx.Status = "QA_OPEN";
        db.RfxStatusHistories.Add(new RfxStatusHistory {
            RfxId = rfxId, FromStatus = "PUBLISHED", ToStatus = "QA_OPEN", ActorId = userId
        });
        await db.SaveChangesAsync();
        // Awaited (not fire-and-forget) — see PublishAsync for why: WebhookService
        // shares this request-scoped DbContext, which isn't safe to use concurrently.
        try   { await webhooks.DispatchAsync(tenantId, "rfx.qa_opened", new { rfxId }); }
        catch (Exception ex) { logger.LogError(ex, "Webhook dispatch failed for RFX {RfxId}", rfxId); }
        return (await GetByIdAsync(rfxId, tenantId))!;
    }

    // ── CLOSE Q&A ─────────────────────────────────────────────────────────────
    public async Task<RfxDetailDto> CloseQaAsync(Guid rfxId, Guid tenantId, Guid userId)
    {
        var rfx = await GetRfxOrThrowAsync(rfxId, tenantId, "QA_OPEN");
        rfx.Status = "QA_CLOSED";
        db.RfxStatusHistories.Add(new RfxStatusHistory {
            RfxId = rfxId, FromStatus = "QA_OPEN", ToStatus = "QA_CLOSED", ActorId = userId
        });
        await db.SaveChangesAsync();
        // Awaited (not fire-and-forget) — see PublishAsync for why.
        try   { await webhooks.DispatchAsync(tenantId, "rfx.qa_closed", new { rfxId }); }
        catch (Exception ex) { logger.LogError(ex, "Webhook dispatch failed for RFX {RfxId}", rfxId); }
        return (await GetByIdAsync(rfxId, tenantId))!;
    }

    // ── MOVE TO EVALUATION ────────────────────────────────────────────────────
    public async Task<RfxDetailDto> MoveToEvaluationAsync(Guid rfxId, Guid tenantId, Guid userId)
    {
        var rfx = await db.RfxEvents
            .Where(r => r.Id == rfxId && r.TenantId == tenantId &&
                        (r.Status == "PUBLISHED" || r.Status == "QA_CLOSED"))
            .FirstOrDefaultAsync()
            ?? throw new InvalidOperationException("RFX must be PUBLISHED or QA_CLOSED to move to evaluation.");

        var prev = rfx.Status;
        rfx.Status = "EVALUATION";
        db.RfxStatusHistories.Add(new RfxStatusHistory {
            RfxId = rfxId, FromStatus = prev, ToStatus = "EVALUATION", ActorId = userId
        });
        await db.SaveChangesAsync();

        // Trigger AI evaluation briefs for all submitted bids
        var bids = await db.Bids
            .Where(b => b.RfxId == rfxId && b.Status == "SUBMITTED")
            .ToListAsync();

        // Awaited sequentially (not fire-and-forget) — see PublishAsync for why:
        // AiService/WebhookService share this request-scoped DbContext.
        foreach (var bid in bids)
        {
            try   { await ai.GenerateEvaluationBriefAsync(bid.Id); }
            catch (Exception ex) { logger.LogError(ex, "Evaluation brief failed for Bid {BidId}", bid.Id); }
        }

        try   { await webhooks.DispatchAsync(tenantId, "rfx.moved_to_evaluation", new { rfxId }); }
        catch (Exception ex) { logger.LogError(ex, "Webhook dispatch failed for RFX {RfxId}", rfxId); }
        return (await GetByIdAsync(rfxId, tenantId))!;
    }

    // ── CANCEL ────────────────────────────────────────────────────────────────
    public async Task<RfxDetailDto> CancelAsync(Guid rfxId, Guid tenantId, Guid userId, string reason)
    {
        var rfx = await db.RfxEvents
            .Where(r => r.Id == rfxId && r.TenantId == tenantId &&
                        r.Status != "AWARDED" && r.Status != "CANCELLED")
            .FirstOrDefaultAsync()
            ?? throw new InvalidOperationException("Cannot cancel this RFX.");

        var prev = rfx.Status;
        rfx.Status            = "CANCELLED";
        rfx.CancelledAt       = DateTime.UtcNow;
        rfx.CancellationReason= reason;
        db.RfxStatusHistories.Add(new RfxStatusHistory {
            RfxId = rfxId, FromStatus = prev, ToStatus = "CANCELLED", ActorId = userId, Reason = reason
        });
        await db.SaveChangesAsync();

        // Notify all invited/bidding suppliers. Awaited sequentially (not
        // fire-and-forget) — see PublishAsync for why.
        try   { await notifications.NotifyRfxCancelledAsync(rfxId); }
        catch (Exception ex) { logger.LogError(ex, "Cancellation notification failed for RFX {RfxId}", rfxId); }
        try   { await webhooks.DispatchAsync(tenantId, "rfx.cancelled", new { rfxId, reason }); }
        catch (Exception ex) { logger.LogError(ex, "Webhook dispatch failed for RFX {RfxId}", rfxId); }

        return (await GetByIdAsync(rfxId, tenantId))!;
    }

    // ── REFERENCE NUMBER ──────────────────────────────────────────────────────
    // Uses SQL SEQUENCE for atomic, collision-free numbering under concurrent requests.
    public async Task<string> GenerateReferenceNumberAsync(Guid tenantId, string rfxType)
    {
        var year = DateTime.UtcNow.Year;
        // NEXT VALUE FOR is atomic — no race condition possible with concurrent publishes.
        // Must materialize with ToListAsync, not FirstAsync/SingleAsync: those apply a
        // TOP(1) by wrapping the raw SQL in a derived table, and SQL Server disallows
        // NEXT VALUE FOR inside subqueries/derived tables.
        var results = await db.Database
            .SqlQuery<int>($"SELECT NEXT VALUE FOR rfx.RfxRefNumberSeq AS Value")
            .ToListAsync();
        return $"{rfxType}-{year}-{results[0]:D4}";
    }

    // ── PRIVATE HELPERS ───────────────────────────────────────────────────────
    private static void ValidateForPublish(RfxEvent rfx)
    {
        var errors = new List<string>();

        if (string.IsNullOrEmpty(rfx.Title) || rfx.Title.Length < 10)
            errors.Add("Title must be at least 10 characters.");
        if (string.IsNullOrEmpty(rfx.ScopeOfWork) || rfx.ScopeOfWork.Length < 100)
            errors.Add("Scope of work must be at least 100 characters.");
        if (rfx.SubmissionDeadline is null || rfx.SubmissionDeadline <= DateTime.UtcNow)
            errors.Add("Submission deadline must be a future date.");
        if (!rfx.NaicsCodes.Any())
            errors.Add("At least one NAICS code is required.");
        if (!rfx.Regions.Any())
            errors.Add("At least one service region is required.");

        if (!string.IsNullOrEmpty(rfx.EvalCriteria))
        {
            var criteria = JsonSerializer.Deserialize<List<EvalCriterionDto>>(rfx.EvalCriteria);
            if (criteria?.Count > 0 == false)
                errors.Add("At least one evaluation criterion is required.");
            else
            {
                var totalWeight = criteria.Sum(c => c.Weight);
                if (totalWeight != 100)
                    errors.Add($"Evaluation criteria weights must sum to 100 (currently {totalWeight}).");
            }
        }
        else
        {
            errors.Add("Evaluation criteria are required.");
        }

        if (errors.Any())
            throw new RfxValidationException(string.Join(" ", errors));
    }

    private async Task<RfxEvent> GetRfxOrThrowAsync(Guid rfxId, Guid tenantId, string requiredStatus)
    {
        return await db.RfxEvents
            .Where(r => r.Id == rfxId && r.TenantId == tenantId && r.Status == requiredStatus)
            .FirstOrDefaultAsync()
            ?? throw new InvalidOperationException($"RFX not found or not in {requiredStatus} status.");
    }

    private static byte CalculateSetupPct(Tenant t)
    {
        var done = new[] { t.BrandingComplete, t.TeamConfigured, t.TemplatesActivated, t.SsoConfigured, t.FirstRfxReady }
            .Count(b => b);
        return (byte)(done * 20);
    }

    private static RfxDetailDto MapToDetail(RfxEvent rfx) => new() {
        Id              = rfx.Id,
        ReferenceNumber = rfx.ReferenceNumber,
        Title           = rfx.Title,
        RfxType         = rfx.RfxType,
        Status          = rfx.Status,
        ScopeOfWork     = rfx.ScopeOfWork,
        EvalCriteria    = rfx.EvalCriteria is null ? null
                            : JsonSerializer.Deserialize<List<EvalCriterionDto>>(rfx.EvalCriteria),
        RequiredDocuments = rfx.RequiredDocuments is null ? null
                            : JsonSerializer.Deserialize<List<RequiredDocDto>>(rfx.RequiredDocuments),
        EstimatedValueMin   = rfx.EstimatedValueMin,
        EstimatedValueMax   = rfx.EstimatedValueMax,
        SubmissionDeadline  = rfx.SubmissionDeadline,
        QaCloseDeadline     = rfx.QaCloseDeadline,
        NaicsCodes          = rfx.NaicsCodes.Select(n => n.NaicsCode).ToList(),
        Regions             = rfx.Regions.Select(r => r.RegionCode).ToList(),
        BidCount            = rfx.Bids.Count(b => b.Status != "WITHDRAWN"),
        EvaluatorCount      = rfx.Evaluators.Count,
        PublishedAt         = rfx.PublishedAt,
        AwardedAt           = rfx.AwardedAt
    };

}

public class RfxValidationException(string message) : Exception(message);
