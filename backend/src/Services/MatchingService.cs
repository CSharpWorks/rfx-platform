using Microsoft.EntityFrameworkCore;
using Rfx.Api.Data;
using Rfx.Api.Entities;
using System.Text.Json;

namespace Rfx.Api.Services;

public interface IMatchingService
{
    Task ScoreAllSuppliersForRfxAsync(Guid rfxId);
    Task ScoreSupplierForAllActiveRfxAsync(Guid supplierId);
    Task RefreshStaleMatchesAsync();
    MatchScoreResult ComputeScore(MatchInput input);
}

public class MatchingService(
    RfxDbContext     db,
    INotificationService     notifications,
    ILogger<MatchingService> logger) : IMatchingService
{
    // ── SCORE CONSTANTS (per Master PRD v3 Section 9.1) ──────────────────────
    private const int NaicsExactPerCode     = 20;  // +20 per exact match, max 60
    private const int NaicsExactMax         = 60;
    private const int NaicsAdjacentPerCode  = 15;  // +15 per adjacent, max 30
    private const int NaicsAdjacentMax      = 30;
    private const int RegionExact           = 30;
    private const int RegionAdjacent        = 15;
    private const int SizeMax               = 10;
    private const int TotalMax              = 100;

    // Alert thresholds
    private const int PaidAlertThreshold    = 40;
    private const int FreeAlertThreshold    = 60;
    private const int MaxAlertsPerDay       = 3;

    // ── SCORE ALL SUPPLIERS FOR ONE RFX ──────────────────────────────────────
    public async Task ScoreAllSuppliersForRfxAsync(Guid rfxId)
    {
        var rfx = await db.RfxEvents
            .Include(r => r.NaicsCodes)
            .Include(r => r.Regions)
            .FirstOrDefaultAsync(r => r.Id == rfxId && r.Status == "PUBLISHED");

        if (rfx is null) return;

        var rfxNaics   = rfx.NaicsCodes.Select(n => n.NaicsCode).ToHashSet();
        var rfxRegions = rfx.Regions.Select(r => r.RegionCode).ToHashSet();

        // Load all active suppliers with their NAICS + regions
        var suppliers = await db.SupplierProfiles
            .Include(s => s.NaicsCodes)
            .Include(s => s.Regions)
            .Where(s => s.IsActive && s.OnboardingComplete)
            .ToListAsync();

        // Load adjacent region mappings
        var regionMappings = await db.ServiceRegions
            .Where(r => rfxRegions.Contains(r.Code))
            .ToDictionaryAsync(r => r.Code, r => r.AdjacentCodes);

        var adjacentRegions = regionMappings.Values
            .Where(v => v is not null)
            .SelectMany(v => JsonSerializer.Deserialize<List<string>>(v!)!)
            .ToHashSet();

        // Load all subsector codes for NAICS adjacent matching
        var rfxSubsectors = rfxNaics.Select(n => n[..4]).ToHashSet();

        int scored = 0, alerted = 0;

        foreach (var supplier in suppliers)
        {
            var supNaics   = supplier.NaicsCodes.Select(n => n.NaicsCode).ToHashSet();
            var supRegions = supplier.Regions.Select(r => r.RegionCode).ToHashSet();

            var input = new MatchInput {
                SupplierNaics       = supNaics,
                SupplierRegions     = supRegions,
                RfxNaics            = rfxNaics,
                RfxRegions          = rfxRegions,
                AdjacentRegions     = adjacentRegions,
                RfxSubsectors       = rfxSubsectors,
                EstimatedValueMax   = rfx.EstimatedValueMax,
                SupplierCompanySize = supplier.CompanySize
            };

            var result = ComputeScore(input);

            // Upsert match record using SQL Server MERGE
            var existing = await db.SupplierRfxMatches
                .FirstOrDefaultAsync(m => m.RfxId == rfxId && m.SupplierId == supplier.Id);

            if (existing is null)
            {
                db.SupplierRfxMatches.Add(new SupplierRfxMatch {
                    RfxId               = rfxId,
                    SupplierId          = supplier.Id,
                    MatchScore          = (byte)result.TotalScore,
                    MatchLevel          = result.MatchLevel,
                    NaicsExactScore     = (byte)result.NaicsExact,
                    NaicsAdjacentScore  = (byte)result.NaicsAdjacent,
                    RegionExactScore    = (byte)result.RegionExact,
                    RegionAdjacentScore = (byte)result.RegionAdjacent,
                    SizeScore           = (byte)result.SizeScore,
                    AlertSent           = false
                });
            }
            else
            {
                existing.MatchScore          = (byte)result.TotalScore;
                existing.MatchLevel          = result.MatchLevel;
                existing.NaicsExactScore     = (byte)result.NaicsExact;
                existing.NaicsAdjacentScore  = (byte)result.NaicsAdjacent;
                existing.RegionExactScore    = (byte)result.RegionExact;
                existing.RegionAdjacentScore = (byte)result.RegionAdjacent;
                existing.SizeScore           = (byte)result.SizeScore;
                existing.ComputedAt          = DateTime.UtcNow;
            }

            scored++;
        }

        await db.SaveChangesAsync();
        logger.LogInformation("Match scoring complete for RFX {RfxId}: {Count} suppliers scored", rfxId, scored);

        // Dispatch proactive alerts (via background service cadence)
        alerted = await DispatchMatchAlertsAsync(rfxId);
        logger.LogInformation("Dispatched {Count} match alerts for RFX {RfxId}", alerted, rfxId);
    }

    // ── SCORE ONE SUPPLIER AGAINST ALL ACTIVE RFX ────────────────────────────
    public async Task ScoreSupplierForAllActiveRfxAsync(Guid supplierId)
    {
        var supplier = await db.SupplierProfiles
            .Include(s => s.NaicsCodes)
            .Include(s => s.Regions)
            .FirstOrDefaultAsync(s => s.Id == supplierId && s.IsActive);

        if (supplier is null) return;

        var activeRfxIds = await db.RfxEvents
            .Where(r => r.Status == "PUBLISHED" || r.Status == "QA_OPEN")
            .Select(r => r.Id)
            .ToListAsync();

        foreach (var rfxId in activeRfxIds)
            await ScoreAllSuppliersForRfxAsync(rfxId); // Reuse full scoring (acceptable at pilot scale)
    }

    // ── REFRESH STALE MATCHES ─────────────────────────────────────────────────
    public async Task RefreshStaleMatchesAsync()
    {
        // Find suppliers updated in the last 5 minutes with no recent match computation
        var staleSupplierIds = await db.SupplierProfiles
            .Where(s => s.IsActive && s.UpdatedAt > DateTime.UtcNow.AddMinutes(-5))
            .Select(s => s.Id)
            .ToListAsync();

        foreach (var supplierId in staleSupplierIds)
            await ScoreSupplierForAllActiveRfxAsync(supplierId);
    }

    // ── CORE SCORING ALGORITHM ────────────────────────────────────────────────
    public MatchScoreResult ComputeScore(MatchInput input)
    {
        // NAICS exact: +20 per code, cap 60
        var naicsExact = Math.Min(
            input.SupplierNaics.Intersect(input.RfxNaics).Count() * NaicsExactPerCode,
            NaicsExactMax);

        // NAICS adjacent: supplier NAICS whose first 4 digits match RFX NAICS first 4 digits
        var supplierSubsectors = input.SupplierNaics.Select(n => n[..4]).ToHashSet();
        var adjacentMatches    = supplierSubsectors.Intersect(input.RfxSubsectors).Count();
        // Subtract exact matches so we don't double count
        var exactSubsectorMatches = input.SupplierNaics.Intersect(input.RfxNaics)
            .Select(n => n[..4]).Distinct().Count();
        var naicsAdjacent = Math.Min(
            Math.Max(0, adjacentMatches - exactSubsectorMatches) * NaicsAdjacentPerCode,
            NaicsAdjacentMax);

        // Region exact
        var regionExact = input.SupplierRegions.Intersect(input.RfxRegions).Any()
            ? RegionExact : 0;

        // Region adjacent
        var regionAdjacent = regionExact == 0 &&
            input.SupplierRegions.Intersect(input.AdjacentRegions).Any()
            ? RegionAdjacent : 0;

        // Company size vs estimated value
        var sizeScore = ComputeSizeScore(input.SupplierCompanySize, input.EstimatedValueMax);

        var total = Math.Min(naicsExact + naicsAdjacent + regionExact + regionAdjacent + sizeScore, TotalMax);

        return new MatchScoreResult {
            TotalScore    = total,
            MatchLevel    = total >= 70 ? "HIGH" : total >= 40 ? "MEDIUM" : "LOW",
            NaicsExact    = naicsExact,
            NaicsAdjacent = naicsAdjacent,
            RegionExact   = regionExact,
            RegionAdjacent= regionAdjacent,
            SizeScore     = sizeScore
        };
    }

    // ── DISPATCH MATCH ALERTS ─────────────────────────────────────────────────
    private async Task<int> DispatchMatchAlertsAsync(Guid rfxId)
    {
        var todayStart = DateTime.UtcNow.Date;
        int dispatched = 0;

        var matches = await db.SupplierRfxMatches
            .Include(m => m.Supplier)
            .Where(m => m.RfxId == rfxId && !m.AlertSent)
            .ToListAsync();

        foreach (var match in matches)
        {
            // Determine threshold based on subscription tier
            var threshold = match.Supplier.SubscriptionTier == "free_account"
                ? FreeAlertThreshold : PaidAlertThreshold;

            if (match.MatchScore < threshold) continue;

            // Check daily cap
            var todayAlertCount = await db.Notifications
                .Where(n => n.SupplierId == match.SupplierId &&
                            n.NotificationType == "MATCH_ALERT" &&
                            n.CreatedAt >= todayStart)
                .CountAsync();

            if (todayAlertCount >= MaxAlertsPerDay) continue;

            await notifications.SendMatchAlertAsync(match.SupplierId, match.RfxId,
                match.MatchLevel, match.MatchScore);

            match.AlertSent   = true;
            match.AlertSentAt = DateTime.UtcNow;
            dispatched++;
        }

        await db.SaveChangesAsync();
        return dispatched;
    }

    private static int ComputeSizeScore(string? companySize, decimal? estimatedValueMax)
    {
        if (companySize is null || estimatedValueMax is null) return 0;

        return (companySize, estimatedValueMax) switch {
            ("1-10",    <= 100_000m)     => SizeMax,
            ("11-50",   <= 500_000m)     => SizeMax,
            ("51-200",  <= 2_000_000m)   => SizeMax,
            ("201-500", <= 10_000_000m)  => SizeMax,
            ("501-1000",<= 50_000_000m)  => SizeMax,
            ("1000+",   _)               => SizeMax,
            _                            => 3  // Partial credit for available-but-mismatched
        };
    }
}

// ─── DTOs ─────────────────────────────────────────────────────────────────────
public record MatchInput
{
    public HashSet<string> SupplierNaics    { get; init; } = [];
    public HashSet<string> SupplierRegions  { get; init; } = [];
    public HashSet<string> RfxNaics        { get; init; } = [];
    public HashSet<string> RfxRegions      { get; init; } = [];
    public HashSet<string> AdjacentRegions  { get; init; } = [];
    public HashSet<string> RfxSubsectors    { get; init; } = [];
    public decimal?        EstimatedValueMax{ get; init; }
    public string?         SupplierCompanySize { get; init; }
}

public record MatchScoreResult
{
    public int    TotalScore    { get; init; }
    public string MatchLevel    { get; init; } = null!;
    public int    NaicsExact    { get; init; }
    public int    NaicsAdjacent { get; init; }
    public int    RegionExact   { get; init; }
    public int    RegionAdjacent{ get; init; }
    public int    SizeScore     { get; init; }
}
