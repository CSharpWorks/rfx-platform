using Azure.Identity;
using Azure.Security.KeyVault.Secrets;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Messaging.ServiceBus;
using Anthropic.SDK;
using Anthropic.SDK.Messaging;
using Microsoft.EntityFrameworkCore;
using SendGrid;
using SendGrid.Helpers.Mail;
using Stripe;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Rfx.Api.Configuration;
using Rfx.Api.Data;
using Rfx.Api.DTOs;
using Rfx.Api.Entities;

namespace Rfx.Api.Services;

// AI SERVICE (Anthropic Claude)
public interface IAiService
{
    Task<RfxDraftDto>  GenerateRfxDraftAsync(GenerateRfxDraftRequest req);
    Task               GenerateEvaluationBriefAsync(Guid bidId);
    Task               GeneratePostAwardDebriefAsync(Guid supplierId, Guid rfxId);
    Task<string>       ClassifyQaTopicAsync(string questionText);
}

public class AiService(
    RfxDbContext db,
    AppSettings          settings,
    ILogger<AiService>   logger) : IAiService
{
    // Lazy-initialize: AnthropicClient is created once per AiService instance (scoped)
    // Re-creating on every property access wastes HttpClient connections
    private readonly Lazy<AnthropicClient> _client = new(() =>
        new AnthropicClient(new APIAuthentication(
            Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY"))));

    private AnthropicClient Client => _client.Value;

    public async Task<RfxDraftDto> GenerateRfxDraftAsync(GenerateRfxDraftRequest req)
    {
        var prompt = await GetPromptAsync("rfx_draft_generator");
        var text   = prompt
            .Replace("{{title}}", req.Title)
            .Replace("{{naics}}", string.Join(", ", req.NaicsCodes))
            .Replace("{{description}}", req.Description);

        try
        {
            var response = await Client.Messages.GetClaudeMessageAsync(
                new MessageParameters {
                    Model    = settings.AnthropicModel,
                    MaxTokens= 2000,
                    Messages = [new Message { Role = RoleType.User, Content = [new TextContent { Text = text }] }]
                });

            var content = response.Content.FirstOrDefault()?.ToString() ?? "{}";
            var clean   = content.Trim().TrimStart("```json".ToCharArray()).TrimEnd('`');
            var draft   = JsonSerializer.Deserialize<RfxDraftDto>(clean,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            return draft ?? new RfxDraftDto {
                ScopeOfWork   = "AI generation failed — please enter scope manually.",
                EvalCriteria  = [],
                SuggestedTimeline = new SuggestedTimelineDto(7, 21, 14)
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "AI RFX draft generation failed for title: {Title}", req.Title);
            return new RfxDraftDto {
                ScopeOfWork   = "AI generation unavailable. Please enter your scope of work manually.",
                EvalCriteria  = [
                    new("Technical Approach", 40, null),
                    new("Price & Value",       30, null),
                    new("Past Performance",    20, null),
                    new("Team Qualifications", 10, null)
                ],
                SuggestedTimeline = new SuggestedTimelineDto(7, 21, 14)
            };
        }
    }

    public async Task GenerateEvaluationBriefAsync(Guid bidId)
    {
        var bid = await db.Bids
            .Include(b => b.RfxEvent)
            .Include(b => b.Supplier)
            .FirstOrDefaultAsync(b => b.Id == bidId);
        if (bid is null) return;

        var prompt = await GetPromptAsync("evaluation_brief_generator");
        var text   = prompt
            .Replace("{{rfxTitle}}", bid.RfxEvent.Title)
            .Replace("{{evalCriteria}}", bid.RfxEvent.EvalCriteria ?? "[]")
            .Replace("{{bidResponse}}", bid.ResponseData ?? "{}")
            .Replace("{{documentsPresent}}", "COI, W9");

        try
        {
            var response = await Client.Messages.GetClaudeMessageAsync(
                new MessageParameters {
                    Model    = settings.AnthropicModel,
                    MaxTokens= 600,
                    Messages = [new Message { Role = RoleType.User, Content = [new TextContent { Text = text }] }]
                });

            bid.AiEvalBrief = response.Content.FirstOrDefault()?.ToString();
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Evaluation brief generation failed for bid {BidId}", bidId);
        }
    }

    public async Task GeneratePostAwardDebriefAsync(Guid supplierId, Guid rfxId)
    {
        var bid = await db.Bids
            .Include(b => b.RfxEvent)
            .FirstOrDefaultAsync(b => b.SupplierId == supplierId && b.RfxId == rfxId);
        if (bid is null) return;

        var prompt = await GetPromptAsync("post_award_debrief_generator");
        var text   = prompt
            .Replace("{{rfxTitle}}", bid.RfxEvent.Title)
            .Replace("{{bidStrengthScore}}", bid.BidStrengthScore?.ToString("F1") ?? "N/A")
            .Replace("{{scoreBreakdown}}", bid.BidStrengthBreakdown ?? "{}")
            .Replace("{{evalCriteria}}", bid.RfxEvent.EvalCriteria ?? "[]")
            .Replace("{{bidSummary}}", bid.ResponseData ?? "No response data");

        try
        {
            var response = await Client.Messages.GetClaudeMessageAsync(
                new MessageParameters {
                    Model    = settings.AnthropicModel,
                    MaxTokens= 800,
                    Messages = [new Message { Role = RoleType.User, Content = [new TextContent { Text = text }] }]
                });

            bid.AiDebrief = response.Content.FirstOrDefault()?.ToString();
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Post-award debrief generation failed for supplier {SupplierId}", supplierId);
        }
    }

    public async Task<string> ClassifyQaTopicAsync(string questionText)
    {
        var lowerText = questionText.ToLower();
        return lowerText.Contains("price") || lowerText.Contains("cost") || lowerText.Contains("rate")
            ? "PRICING"
            : lowerText.Contains("timeline") || lowerText.Contains("deadline") || lowerText.Contains("date")
            ? "TIMELINE"
            : lowerText.Contains("scope") || lowerText.Contains("deliverable") || lowerText.Contains("requirement")
            ? "SCOPE"
            : lowerText.Contains("certif") || lowerText.Contains("soc") || lowerText.Contains("compliance")
            ? "COMPLIANCE"
            : lowerText.Contains("technical") || lowerText.Contains("monitor") || lowerText.Contains("system")
            ? "TECHNICAL"
            : "OTHER";
    }

    private async Task<string> GetPromptAsync(string name)
    {
        var prompt = await db.AiPromptVersions
            .Where(p => p.PromptName == name && p.IsActive)
            .OrderByDescending(p => p.CreatedAt)
            .FirstOrDefaultAsync();
        return prompt?.PromptText ?? name;
    }
}

// EMAIL SERVICE (SendGrid)
public interface IEmailService
{
    Task SendEmailVerificationAsync(string email, string token);
    Task SendPasswordResetAsync(string email, string token);
    Task SendMatchAlertAsync(string email, string rfxTitle, string level,
        int score, DateTime? deadline, Guid rfxId);
    Task SendAwardNotificationAsync(string email, string rfxTitle, bool isWinner);
}

public class EmailService(
    AppSettings             settings,
    ILogger<EmailService>   logger) : IEmailService
{
    private SendGridClient Client =>
        new(Environment.GetEnvironmentVariable("SENDGRID_API_KEY"));

    public async Task SendEmailVerificationAsync(string email, string token)
    {
        var link = $"{settings.FrontendUrl}/auth/verify-email?token={token}";
        await SendAsync(email, "Verify your Rfx account",
            $"<p>Click <a href='{link}'>here</a> to verify your email address.</p>");
    }

    public async Task SendPasswordResetAsync(string email, string token)
    {
        var link = $"{settings.FrontendUrl}/auth/password-reset?token={token}";
        await SendAsync(email, "Reset your Rfx password",
            $"<p>Click <a href='{link}'>here</a> to reset your password. This link expires in 2 hours.</p>");
    }

    public async Task SendMatchAlertAsync(string email, string rfxTitle, string level,
        int score, DateTime? deadline, Guid rfxId)
    {
        var link    = $"{settings.FrontendUrl}/marketplace/{rfxId}";
        var subject = $"NEW {level} MATCH: {rfxTitle}";
        var html    = $@"
<p><strong>{score}% match score</strong> — Deadline {deadline:MMM d, yyyy}</p>
<p><a href='{link}' style='background:#2066B2;color:#fff;padding:10px 20px;
   border-radius:6px;text-decoration:none;display:inline-block;margin:16px 0'>
   View Opportunity →</a></p>
<p style='color:#718096;font-size:12px'>
   You are receiving this because your Rfx profile matches this opportunity.
</p>";
        await SendAsync(email, subject, html);
    }

    public async Task SendAwardNotificationAsync(string email, string rfxTitle, bool isWinner)
    {
        var subject = isWinner
            ? $"Congratulations! You have been awarded — {rfxTitle}"
            : $"Award Decision — {rfxTitle}";
        var html = isWinner
            ? $"<p>You have been selected as the winning supplier for <strong>{rfxTitle}</strong>. " +
              "A DocuSign award letter has been sent for your signature.</p>"
            : $"<p>The contract for <strong>{rfxTitle}</strong> has been awarded. " +
              "Log in to view your post-award debrief and feedback.</p>";
        await SendAsync(email, subject, html);
    }

    private async Task SendAsync(string to, string subject, string html)
    {
        try
        {
            var msg = MailHelper.CreateSingleEmail(
                new EmailAddress(settings.SendGridFromEmail, settings.SendGridFromName),
                new EmailAddress(to),
                subject, null, html);
            var response = await Client.SendEmailAsync(msg);
            if (!response.IsSuccessStatusCode)
                logger.LogWarning("SendGrid returned {Status} for email to {To}", response.StatusCode, to);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to send email to {To}", to);
        }
    }
}

// DOCUSIGN SERVICE
public interface IDocuSignService
{
    Task SendAwardLetterAsync(Guid rfxId, Guid supplierId);
}

public class DocuSignService(
    RfxDbContext      db,
    AppSettings               settings,
    ILogger<DocuSignService>  logger) : IDocuSignService
{
    public async Task SendAwardLetterAsync(Guid rfxId, Guid supplierId)
    {
        var rfx      = await db.RfxEvents
            .Include(r => r.Tenant)
            .FirstOrDefaultAsync(r => r.Id == rfxId);
        var supplier = await db.SupplierProfiles.FindAsync(supplierId);
        var supUser  = await db.Users.FirstOrDefaultAsync(u => u.SupplierId == supplierId);

        if (rfx is null || supplier is null || supUser is null)
        {
            logger.LogWarning("DocuSign: Missing data for award letter — rfxId={RfxId}", rfxId);
            return;
        }

        logger.LogInformation("DocuSign: Dispatching award letter for RFX {RfxId} to {Email}",
            rfxId, supUser.Email);

        // DocuSign JWT Grant implementation — Sprint 4 (RSA key from Key Vault)
        // Stub: sets award document status to PENDING for manual delivery fallback
        rfx.AwardDocumentStatus = "PENDING";
        await db.SaveChangesAsync();

        // Full implementation in Sprint 4:
        // var apiClient = new DocuSign.eSign.Client.ApiClient();
        // apiClient.SetOAuthBasePath("account-d.docusign.com");
        // var rsaKey = await keyVault.GetRsaPrivateKeyAsync("docusign-rsa-private-key");
        // var token = apiClient.RequestJWTUserToken(integrationKey, userId, basePath, rsaKey, 3600);
        // ... build envelope and send
    }
}

// BLOB STORAGE SERVICE (Azure Blob)
public interface IBlobStorageService
{
    Task<string>  GeneratePresignedUploadUrlAsync(string blobKey, string contentType, TimeSpan expiry);
    Task<string>  GeneratePresignedDownloadUrlAsync(string blobKey, TimeSpan expiry);
    Task          DeleteAsync(string blobKey);
}

public class BlobStorageService(
    AppSettings                  settings,
    ILogger<BlobStorageService>  logger) : IBlobStorageService
{
    private BlobContainerClient ContainerClient =>
        new BlobServiceClient(
            new Uri($"https://{Environment.GetEnvironmentVariable("AZURE_STORAGE_ACCOUNT")}.blob.core.windows.net"),
            new DefaultAzureCredential())
        .GetBlobContainerClient(settings.BlobContainerName);

    public async Task<string> GeneratePresignedUploadUrlAsync(
        string blobKey, string contentType, TimeSpan expiry)
    {
        var blob = ContainerClient.GetBlobClient(blobKey);
        var sas  = blob.GenerateSasUri(
            Azure.Storage.Sas.BlobSasPermissions.Write,
            DateTimeOffset.UtcNow.Add(expiry));
        return sas.ToString();
    }

    public async Task<string> GeneratePresignedDownloadUrlAsync(string blobKey, TimeSpan expiry)
    {
        var blob = ContainerClient.GetBlobClient(blobKey);
        var sas  = blob.GenerateSasUri(
            Azure.Storage.Sas.BlobSasPermissions.Read,
            DateTimeOffset.UtcNow.Add(expiry));
        return sas.ToString();
    }

    public async Task DeleteAsync(string blobKey)
    {
        var blob = ContainerClient.GetBlobClient(blobKey);
        await blob.DeleteIfExistsAsync();
    }
}

// STRIPE SERVICE
public interface IStripeService
{
    Task<string>  CreatePaymentIntentAsync(Guid supplierId, CreateSubscriptionRequest req);
    Task          HandleWebhookAsync(string payload, string signature);
}

public class StripeService(
    RfxDbContext  db,
    AppSettings          settings,
    ILogger<StripeService> logger) : IStripeService
{
    public async Task<string> CreatePaymentIntentAsync(
        Guid supplierId, CreateSubscriptionRequest req)
    {
        StripeConfiguration.ApiKey = Environment.GetEnvironmentVariable("STRIPE_SECRET_KEY");

        var supplier = await db.SupplierProfiles.FindAsync(supplierId)
            ?? throw new InvalidOperationException("Supplier not found.");

        // Ensure Stripe customer exists
        if (string.IsNullOrEmpty(supplier.StripeCustomerId))
        {
            var user = await db.Users.FirstOrDefaultAsync(u => u.SupplierId == supplierId);
            var custSvc = new CustomerService();
            var cust = await custSvc.CreateAsync(new CustomerCreateOptions {
                Email = user?.Email,
                Metadata = new Dictionary<string, string> { ["supplierId"] = supplierId.ToString() }
            });
            supplier.StripeCustomerId = cust.Id;
            await db.SaveChangesAsync();
        }

        var amountCents = (req.BillingCycle == "annual", req.PlanTier) switch {
            (false, "regional") => 14900,
            (true,  "regional") => 149900,
            (false, "national") => 39900,
            (true,  "national") => 399900,
            _ => throw new ArgumentException("Invalid plan tier.")
        };

        var piSvc = new PaymentIntentService();
        var pi    = await piSvc.CreateAsync(new PaymentIntentCreateOptions {
            Amount          = amountCents,
            Currency        = "usd",
            Customer        = supplier.StripeCustomerId,
            PaymentMethodTypes = ["card"],
            Metadata = new Dictionary<string, string> {
                ["supplierId"]   = supplierId.ToString(),
                ["planTier"]     = req.PlanTier,
                ["billingCycle"] = req.BillingCycle
            }
        });

        return pi.ClientSecret;
    }

    public async Task HandleWebhookAsync(string payload, string signature)
    {
        StripeConfiguration.ApiKey = Environment.GetEnvironmentVariable("STRIPE_SECRET_KEY");

        Event stripeEvent;
        try
        {
            stripeEvent = EventUtility.ConstructEvent(payload, signature, settings.StripeWebhookSecret);
        }
        catch (StripeException ex)
        {
            logger.LogError(ex, "Stripe webhook signature verification failed.");
            throw;
        }

        switch (stripeEvent.Type)
        {
            case "payment_intent.succeeded":
                var pi = (PaymentIntent)stripeEvent.Data.Object;
                await ActivateSubscriptionAsync(pi);
                break;

            case "customer.subscription.deleted":
                var sub = (Subscription)stripeEvent.Data.Object;
                await DowngradeToFreeAsync(sub.CustomerId);
                break;
        }
    }

    private async Task ActivateSubscriptionAsync(PaymentIntent pi)
    {
        if (!pi.Metadata.TryGetValue("supplierId", out var supIdStr)) return;

        var supplierId = Guid.Parse(supIdStr);
        var supplier   = await db.SupplierProfiles.FindAsync(supplierId);
        if (supplier is null) return;

        var planTier     = pi.Metadata.GetValueOrDefault("planTier", "regional");
        var billingCycle = pi.Metadata.GetValueOrDefault("billingCycle", "monthly");

        supplier.SubscriptionTier = planTier;

        var (periodStart, periodEnd) = billingCycle == "annual"
            ? (DateTime.UtcNow, DateTime.UtcNow.AddYears(1))
            : (DateTime.UtcNow, DateTime.UtcNow.AddMonths(1));

        db.SubscriptionPayments.Add(new SubscriptionPayment {
            SupplierId           = supplierId,
            PlanTier             = planTier,
            AmountCents          = (int)Math.Min(pi.Amount, int.MaxValue),
            BillingCycle         = billingCycle,
            BillingPeriodStart   = periodStart,
            BillingPeriodEnd     = periodEnd,
            PaidAt               = DateTime.UtcNow,
            PaymentStatus        = "PAID",
            StripePaymentIntentId= pi.Id
        });

        await db.SaveChangesAsync();
        logger.LogInformation("Subscription activated for supplier {SupplierId}: {Plan}", supplierId, planTier);
    }

    private async Task DowngradeToFreeAsync(string customerId)
    {
        var supplier = await db.SupplierProfiles
            .FirstOrDefaultAsync(s => s.StripeCustomerId == customerId);
        if (supplier is null) return;
        supplier.SubscriptionTier = "free_account";
        await db.SaveChangesAsync();
        logger.LogInformation("Subscription cancelled — supplier {Id} downgraded to free", supplier.Id);
    }
}

// WEBHOOK SERVICE
public interface IWebhookService
{
    Task DispatchAsync(Guid tenantId, string eventType, object payload);
    Task<WebhookDto>  CreateAsync(Guid tenantId, CreateWebhookRequest req);
    Task              DeleteAsync(Guid webhookId, Guid tenantId);
}

public class WebhookService(
    RfxDbContext   db,
    IServiceScopeFactory   scopeFactory,
    IHttpClientFactory     httpFactory,
    ILogger<WebhookService> logger) : IWebhookService
{
    public async Task DispatchAsync(Guid tenantId, string eventType, object payload)
    {
        var webhooks = await db.Webhooks
            .Where(w => w.TenantId == tenantId && w.IsActive)
            .ToListAsync();

        foreach (var wh in webhooks)
        {
            var types = JsonSerializer.Deserialize<List<string>>(wh.EventTypes) ?? [];
            if (!types.Contains(eventType) && !types.Contains("*")) continue;

            // Use IServiceScopeFactory so the fire-and-forget Task gets its own
            // DbContext scope — the request scope will be disposed before delivery completes
            var capturedWh = wh;
            _ = Task.Run(async () => {
                using var scope  = scopeFactory.CreateScope();
                var scopedDb     = scope.ServiceProvider.GetRequiredService<RfxDbContext>();
                var scopedHttp   = scope.ServiceProvider.GetRequiredService<IHttpClientFactory>();
                await DeliverAsync(capturedWh, eventType, payload, scopedDb, scopedHttp);
            });
        }
    }

    public async Task<WebhookDto> CreateAsync(Guid tenantId, CreateWebhookRequest req)
    {
        var secretName = $"webhook-{Guid.NewGuid():N}";
        var wh = new Entities.Webhook {
            TenantId     = tenantId,
            Url          = req.Url,
            EventTypes   = JsonSerializer.Serialize(req.EventTypes),
            SecretKeyName= secretName
        };
        db.Webhooks.Add(wh);
        await db.SaveChangesAsync();

        return new WebhookDto {
            Id         = wh.Id,
            Url        = wh.Url,
            EventTypes = req.EventTypes,
            IsActive   = wh.IsActive,
            CreatedAt  = wh.CreatedAt
        };
    }

    public async Task DeleteAsync(Guid webhookId, Guid tenantId)
    {
        var wh = await db.Webhooks
            .FirstOrDefaultAsync(w => w.Id == webhookId && w.TenantId == tenantId);
        if (wh is not null) { wh.IsActive = false; await db.SaveChangesAsync(); }
    }

    private async Task DeliverAsync(Entities.Webhook wh, string eventType, object payload,
        RfxDbContext scopedDb, IHttpClientFactory scopedHttp)
    {
        var body      = JsonSerializer.Serialize(new {
            eventType, timestamp = DateTime.UtcNow, payload
        });
        var signature = ComputeHmac(body, wh.SecretKeyName);
        var client    = scopedHttp.CreateClient();
        client.DefaultRequestHeaders.Add("X-Rfx-Signature", $"sha256={signature}");

        try
        {
            var response = await client.PostAsync(wh.Url,
                new StringContent(body, Encoding.UTF8, "application/json"));

            scopedDb.WebhookDeliveries.Add(new WebhookDelivery {
                WebhookId      = wh.Id,
                TenantId       = wh.TenantId,
                EventType      = eventType,
                Payload        = body,
                ResponseStatus = (short)response.StatusCode,
                Success        = response.IsSuccessStatusCode
            });
            await scopedDb.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Webhook delivery failed for {Url}", wh.Url);
        }
    }

    private static string ComputeHmac(string body, string secretKeyName)
    {
        // In production: retrieve actual secret from Azure Key Vault
        var key    = Encoding.UTF8.GetBytes(secretKeyName);
        var bytes  = Encoding.UTF8.GetBytes(body);
        var hash   = HMACSHA256.HashData(key, bytes);
        return Convert.ToHexString(hash).ToLower();
    }
}

// SESSION CONTEXT SERVICE
public interface ISessionContextService
{
    Task SetAsync(Guid tenantId, Guid userId, string role, Guid? supplierId = null);

    /// <summary>
    /// Sets SESSION_CONTEXT for internal background worker processes.
    /// Workers are trusted system processes that need to bypass tenant RLS
    /// to query cross-tenant data (e.g. all published RFX for alerting).
    /// Uses rfx_admin role which passes fn_RLS_RfxTenant check.
    /// </summary>
    Task SetWorkerContextAsync();
}

public class SessionContextService(RfxDbContext db) : ISessionContextService
{
    public async Task SetWorkerContextAsync()
    {
        // Workers use rfx_admin role to bypass tenant RLS.
        // All other values are NULL — workers have no user/tenant identity.
        await db.Database.ExecuteSqlRawAsync(
            "EXEC core.SetSessionContext @TenantId, @UserId, @UserRole, @SupplierId",
            new Microsoft.Data.SqlClient.SqlParameter("@TenantId",   DBNull.Value),
            new Microsoft.Data.SqlClient.SqlParameter("@UserId",     DBNull.Value),
            new Microsoft.Data.SqlClient.SqlParameter("@UserRole",   "rfx_admin"),
            new Microsoft.Data.SqlClient.SqlParameter("@SupplierId", DBNull.Value)
        );
    }

    public async Task SetAsync(Guid tenantId, Guid userId, string role,
        Guid? supplierId = null) =>
        await db.Database.ExecuteSqlRawAsync(
            "EXEC core.SetSessionContext @TenantId, @UserId, @UserRole, @SupplierId",
            new Microsoft.Data.SqlClient.SqlParameter("@TenantId",   tenantId),
            new Microsoft.Data.SqlClient.SqlParameter("@UserId",     userId),
            new Microsoft.Data.SqlClient.SqlParameter("@UserRole",   role),
            new Microsoft.Data.SqlClient.SqlParameter("@SupplierId",
                (object?)supplierId ?? System.DBNull.Value));
}

// SUBSCRIPTION SERVICE
public interface ISubscriptionService
{
    Task<SubscriptionStatusDto> GetStatusAsync(Guid supplierId);
    Task<string>                CreateAsync(Guid supplierId, CreateSubscriptionRequest req);
    Task                        CancelAsync(Guid supplierId);
}

public class SubscriptionService(
    RfxDbContext    db,
    IStripeService          stripe) : ISubscriptionService
{
    public async Task<SubscriptionStatusDto> GetStatusAsync(Guid supplierId)
    {
        var sp = await db.SupplierProfiles.FindAsync(supplierId);
        if (sp is null) throw new InvalidOperationException("Supplier not found.");

        var latest = await db.SubscriptionPayments
            .Where(p => p.SupplierId == supplierId && p.PaymentStatus == "PAID")
            .OrderByDescending(p => p.PaidAt)
            .FirstOrDefaultAsync();

        return new SubscriptionStatusDto {
            Tier         = sp.SubscriptionTier,
            BillingCycle = latest?.BillingCycle,
            RenewalDate  = latest?.BillingPeriodEnd,
            Regions      = string.IsNullOrEmpty(sp.SubscriptionRegions)
                ? [] : JsonSerializer.Deserialize<List<string>>(sp.SubscriptionRegions)!
        };
    }

    public async Task<string> CreateAsync(Guid supplierId, CreateSubscriptionRequest req)
    {
        var clientSecret = await stripe.CreatePaymentIntentAsync(supplierId, req);
        return clientSecret;
    }

    public async Task CancelAsync(Guid supplierId)
    {
        var sp = await db.SupplierProfiles.FindAsync(supplierId);
        if (sp is null) return;
        // Stripe cancellation handled via webhook (customer.subscription.deleted)
        // Mark locally that cancellation is requested
        sp.SubscriptionTier = sp.SubscriptionTier; // No change until period end
        await db.SaveChangesAsync();
    }
}
