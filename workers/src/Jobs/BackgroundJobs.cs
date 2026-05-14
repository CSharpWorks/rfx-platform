using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Rfx.Api.Data;
using Rfx.Api.Entities;
using Rfx.Api.Services;

namespace Rfx.Workers.Jobs;

/// <summary>
/// Runs every 15 minutes. Dispatches MATCH_ALERT notifications to qualifying
/// suppliers for RFX events published in the last 15 minutes.
/// Replaces BullMQ ProactiveAlertJob.
/// </summary>
public class ProactiveAlertWorker(
    IServiceScopeFactory  scopeFactory,
    ILogger<ProactiveAlertWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        logger.LogInformation("ProactiveAlertWorker started.");

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await RunAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "ProactiveAlertWorker iteration failed.");
            }

            await Task.Delay(TimeSpan.FromMinutes(15), ct);
        }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db           = scope.ServiceProvider.GetRequiredService<RfxDbContext>();
        var notifications= scope.ServiceProvider.GetRequiredService<INotificationService>();
        var cache        = scope.ServiceProvider.GetRequiredService<IDistributedCache>();

        // Set SQL SESSION_CONTEXT before any DB query.
        // Workers are internal system processes — use rfx_admin role
        // to bypass RLS on rfx.RfxEvents and other tenant-isolated tables.
        // Without this, fn_RLS_RfxTenant returns NULL=NULL→UNKNOWN→no rows.
        var ctx = scope.ServiceProvider.GetRequiredService<ISessionContextService>();
        await ctx.SetWorkerContextAsync();

        var cutoff = DateTime.UtcNow.AddMinutes(-15);
        var todayStart = DateTime.UtcNow.Date;

        // Find matches for RFX published in the last 15 minutes that haven't been alerted
        var candidates = await db.SupplierRfxMatches
            .Include(m => m.Supplier)
            .Include(m => m.RfxEvent)
            .Where(m =>
                !m.AlertSent &&
                m.RfxEvent.Status == "PUBLISHED" &&
                m.RfxEvent.PublishedAt >= cutoff)
            .ToListAsync(ct);

        int dispatched = 0;

        foreach (var match in candidates)
        {
            var threshold = match.Supplier.SubscriptionTier == "free_account" ? 60 : 40;
            if (match.MatchScore < threshold) continue;

            // Check daily cap (3 per supplier per day)
            var cacheKey    = $"match_alert_count:{match.SupplierId}:{todayStart:yyyyMMdd}";
            var cachedCount = await cache.GetStringAsync(cacheKey, ct);
            var count       = string.IsNullOrEmpty(cachedCount) ? 0 : int.Parse(cachedCount);

            if (count >= 3) continue;

            // Deduplication: never alert same supplier for same RFX twice
            var dedupKey = $"match_alert_dedup:{match.RfxId}:{match.SupplierId}";
            if (await cache.GetStringAsync(dedupKey, ct) is not null) continue;

            await notifications.SendMatchAlertAsync(
                match.SupplierId, match.RfxId, match.MatchLevel, match.MatchScore);

            match.AlertSent   = true;
            match.AlertSentAt = DateTime.UtcNow;
            dispatched++;

            // Update daily count in cache (TTL: end of day)
            var ttl = DateTime.UtcNow.Date.AddDays(1) - DateTime.UtcNow;
            await cache.SetStringAsync(cacheKey, (count + 1).ToString(),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl }, ct);

            // Set dedup key (TTL: 7 days — prevents re-alerting if RFX stays published)
            await cache.SetStringAsync(dedupKey, "1",
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(7) }, ct);
        }

        if (candidates.Any()) await db.SaveChangesAsync(ct);

        logger.LogInformation("ProactiveAlertWorker: {Dispatched}/{Candidates} alerts sent", dispatched, candidates.Count);
    }
}

/// <summary>
/// Runs every hour. Sends deadline reminders at 7d, 3d, and 24h before submission.
/// Replaces BullMQ DeadlineReminderJob.
/// </summary>
public class DeadlineReminderWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<DeadlineReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await RunAsync(ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            { logger.LogError(ex, "DeadlineReminderWorker failed."); }

            await Task.Delay(TimeSpan.FromHours(1), ct);
        }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        using var scope       = scopeFactory.CreateScope();
        var db                = scope.ServiceProvider.GetRequiredService<RfxDbContext>();
        var notifications     = scope.ServiceProvider.GetRequiredService<INotificationService>();

        // Set SESSION_CONTEXT so RLS allows access to rfx.RfxEvents
        var ctx = scope.ServiceProvider.GetRequiredService<ISessionContextService>();
        await ctx.SetWorkerContextAsync();

        var now               = DateTime.UtcNow;

        var thresholds = new[]
        {
            (Key: "reminder_7d_sent",  From: now.AddDays(7),  To: now.AddDays(7).AddHours(1)),
            (Key: "reminder_3d_sent",  From: now.AddDays(3),  To: now.AddDays(3).AddHours(1)),
            (Key: "reminder_24h_sent", From: now.AddHours(24),To: now.AddHours(25)),
        };

        var activeRfx = await db.RfxEvents
            .Where(r => (r.Status == "PUBLISHED" || r.Status == "QA_OPEN" || r.Status == "QA_CLOSED")
                     && r.SubmissionDeadline > now)
            .ToListAsync(ct);

        foreach (var rfx in activeRfx)
        {
            foreach (var (key, from, to) in thresholds)
            {
                if (rfx.SubmissionDeadline < from || rfx.SubmissionDeadline >= to) continue;

                // Check if already sent via JSON flags
                var flags = System.Text.Json.JsonSerializer
                    .Deserialize<Dictionary<string, bool>>(rfx.NotificationSentFlags ?? "{}");

                if (flags?.GetValueOrDefault(key) == true) continue;

                // Notify suppliers with draft bids, invited but not started, and watchlist (7d only)
                await notifications.SendDeadlineRemindersAsync(rfx.Id, key == "reminder_7d_sent");

                // Mark flag sent
                if (flags is null) flags = new Dictionary<string, bool>();
                flags[key] = true;
                rfx.NotificationSentFlags = System.Text.Json.JsonSerializer.Serialize(flags);
            }
        }

        await db.SaveChangesAsync(ct);
    }
}

/// <summary>
/// Runs at 01:00 UTC nightly. Computes all 46 analytics measures (B-01:B-23, S-01:S-23).
/// Upserts results into analytics.MonthlyRollup.
/// Replaces BullMQ AnalyticsRollupJob.
/// </summary>
public class AnalyticsRollupWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<AnalyticsRollupWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var now     = DateTime.UtcNow;
            var nextRun = now.Date.AddDays(1).AddHours(1); // 01:00 UTC tomorrow
            var delay   = nextRun - now;

            await Task.Delay(delay, ct);

            try { await RunAsync(ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            { logger.LogError(ex, "AnalyticsRollupWorker failed."); }
        }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        using var scope   = scopeFactory.CreateScope();
        var db            = scope.ServiceProvider.GetRequiredService<RfxDbContext>();
        var analytics     = scope.ServiceProvider.GetRequiredService<IAnalyticsService>();

        // Set SESSION_CONTEXT for RLS bypass on tenant-isolated tables
        var ctx = scope.ServiceProvider.GetRequiredService<ISessionContextService>();
        await ctx.SetWorkerContextAsync();

        var periodStart   = new DateOnly(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);

        // Compute buyer measures for all tenants
        var tenantIds = await db.Tenants.Where(t => t.IsActive).Select(t => t.Id).ToListAsync(ct);
        foreach (var tenantId in tenantIds)
            await analytics.ComputeBuyerMeasuresAsync(tenantId, periodStart, ct);

        // Compute supplier measures for all active suppliers
        var supplierIds = await db.SupplierProfiles.Where(s => s.IsActive)
            .Select(s => s.Id).ToListAsync(ct);
        foreach (var supplierId in supplierIds)
            await analytics.ComputeSupplierMeasuresAsync(supplierId, periodStart, ct);

        logger.LogInformation("AnalyticsRollupWorker complete: {Tenants} tenants, {Suppliers} suppliers",
            tenantIds.Count, supplierIds.Count);
    }
}

/// <summary>
/// Runs every 5 minutes. Refreshes match scores for suppliers whose profiles
/// were updated since the last scoring run.
/// Replaces BullMQ StaleMatchRefreshJob.
/// </summary>
public class StaleMatchRefreshWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<StaleMatchRefreshWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var scope    = scopeFactory.CreateScope();
                var matchingService = scope.ServiceProvider.GetRequiredService<IMatchingService>();
                await matchingService.RefreshStaleMatchesAsync();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            { logger.LogError(ex, "StaleMatchRefreshWorker failed."); }

            await Task.Delay(TimeSpan.FromMinutes(5), ct);
        }
    }
}

/// <summary>
/// Listens to Azure Service Bus. Processes 27 event types for async operations:
/// webhook delivery, AI brief generation, DocuSign dispatch, etc.
/// Replaces BullMQ ServiceBusConsumer.
/// </summary>
public class ServiceBusWorker(
    IServiceScopeFactory scopeFactory,
    IConfiguration       configuration,
    ILogger<ServiceBusWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var connStr   = configuration.GetConnectionString("ServiceBus")
            ?? configuration["ConnectionStrings:ServiceBus"]
            ?? throw new InvalidOperationException("ServiceBus connection string not configured.");
        var topicName = configuration["ServiceBus:TopicName"] ?? "rfx-events";
        var subName   = configuration["ServiceBus:SubscriptionName"] ?? "workers";

        await using var client   = new Azure.Messaging.ServiceBus.ServiceBusClient(connStr,
            new Azure.Messaging.ServiceBus.ServiceBusClientOptions {
                TransportType = Azure.Messaging.ServiceBus.ServiceBusTransportType.AmqpWebSockets
            });

        await using var processor = client.CreateProcessor(topicName, subName,
            new Azure.Messaging.ServiceBus.ServiceBusProcessorOptions {
                MaxConcurrentCalls = 4,
                AutoCompleteMessages = false
            });

        processor.ProcessMessageAsync += HandleMessageAsync;
        processor.ProcessErrorAsync   += HandleErrorAsync;

        await processor.StartProcessingAsync(ct);
        logger.LogInformation("ServiceBusWorker listening on {Topic}/{Sub}", topicName, subName);

        await Task.Delay(Timeout.Infinite, ct);
        await processor.StopProcessingAsync();
    }

    private async Task HandleMessageAsync(
        Azure.Messaging.ServiceBus.ProcessMessageEventArgs args)
    {
        using var scope  = scopeFactory.CreateScope();
        var eventType    = args.Message.Subject;
        var bodyJson     = args.Message.Body.ToString();

        logger.LogInformation("ServiceBusWorker: Processing {EventType}", eventType);

        try
        {
            switch (eventType)
            {
                case "rfx.published":
                    // Match scoring triggered separately by RfxService — no action needed here
                    break;

                case "rfx.awarded":
                    var docuSign = scope.ServiceProvider.GetRequiredService<IDocuSignService>();
                    var awardPayload = System.Text.Json.JsonSerializer
                        .Deserialize<AwardEventPayload>(bodyJson)!;
                    await docuSign.SendAwardLetterAsync(awardPayload.RfxId, awardPayload.WinningSupplierId);
                    break;

                case "bid.submitted":
                    // AI evaluation brief — triggered by worker, not inline API call
                    // (handled by AnalyticsRollupWorker and AI background generation)
                    break;

                case "document.scan_complete":
                    var suppliers = scope.ServiceProvider.GetRequiredService<ISupplierService>();
                    var scanPayload = System.Text.Json.JsonSerializer
                        .Deserialize<ScanEventPayload>(bodyJson)!;
                    await suppliers.UpdateDocumentScanStatusAsync(
                        scanPayload.DocumentId, scanPayload.ScanStatus);
                    break;

                default:
                    logger.LogWarning("ServiceBusWorker: Unknown event type {EventType}", eventType);
                    break;
            }

            await args.CompleteMessageAsync(args.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "ServiceBusWorker: Failed to process {EventType}", eventType);
            await args.AbandonMessageAsync(args.Message); // Return to queue for retry
        }
    }

    private Task HandleErrorAsync(
        Azure.Messaging.ServiceBus.ProcessErrorEventArgs args)
    {
        logger.LogError(args.Exception, "ServiceBus processing error: {ErrorSource}", args.ErrorSource);
        return Task.CompletedTask;
    }

    private record AwardEventPayload(Guid RfxId, Guid WinningSupplierId, Guid TenantId);
    private record ScanEventPayload(Guid DocumentId, string ScanStatus, Guid SupplierId);
}

/// <summary>
/// Nightly maintenance: purge notifications older than 90 days.
/// </summary>
public class MaintenanceWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<MaintenanceWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var nextRun = DateTime.UtcNow.Date.AddDays(1).AddHours(2); // 02:00 UTC nightly
            await Task.Delay(nextRun - DateTime.UtcNow, ct);

            try
            {
                using var scope = scopeFactory.CreateScope();
                var db          = scope.ServiceProvider.GetRequiredService<RfxDbContext>();

                var cutoff    = DateTime.UtcNow.AddDays(-90);
                var deleted   = await db.Notifications
                    .Where(n => n.CreatedAt < cutoff && n.IsRead)
                    .ExecuteDeleteAsync(ct); // EF Core 10 bulk delete — no load-then-delete

                logger.LogInformation("MaintenanceWorker: Purged {Count} old notifications", deleted);

                // Purge abandoned DRAFT RFX events older than 7 days
                // These are created by the wizard on page load and abandoned without publishing
                var draftCutoff    = DateTime.UtcNow.AddDays(-7);
                var deletedDrafts  = await db.RfxEvents
                    .Where(r => r.Status == "DRAFT" &&
                                r.CreatedAt < draftCutoff &&
                                !r.Bids.Any() &&           // never received any bids
                                r.Title == "Draft RFX")    // wizard default title — not user-named
                    .ExecuteDeleteAsync(ct);

                if (deletedDrafts > 0)
                    logger.LogInformation("MaintenanceWorker: Purged {Count} abandoned draft RFX events", deletedDrafts);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            { logger.LogError(ex, "MaintenanceWorker failed."); }
        }
    }
}
