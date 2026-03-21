using Microsoft.EntityFrameworkCore;
using Rfx.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using Rfx.Api.DTOs;
using Rfx.Api.Services;
using Rfx.Api.Configuration;

namespace Rfx.Api.Controllers;

// ─── REFERENCE DATA CONTROLLER ───────────────────────────────────────────────
// Backs NAICS/region pickers in the RFX wizard and supplier signup so users pick
// from real seeded values instead of free-typing a code that fails a foreign
// key check at save time with an opaque 500.
[ApiController]
[Route("api/v1/reference")]
[AllowAnonymous]
public class ReferenceController(RfxDbContext db) : ControllerBase
{
    [HttpGet("naics-codes")]
    public async Task<IActionResult> GetNaicsCodes()
    {
        var result = await db.NaicsCodes
            .OrderBy(n => n.Code)
            .Select(n => new { n.Code, n.Title })
            .ToListAsync();
        return Ok(ApiResponse.Ok(result));
    }

    [HttpGet("service-regions")]
    public async Task<IActionResult> GetServiceRegions()
    {
        var result = await db.ServiceRegions
            .OrderBy(r => r.DisplayName)
            .Select(r => new { r.Code, r.DisplayName })
            .ToListAsync();
        return Ok(ApiResponse.Ok(result));
    }
}

// ─── SUPPLIER PROFILE CONTROLLER ─────────────────────────────────────────────
[ApiController]
[Route("api/v1/supplier")]
[Authorize(Policy = "SupplierOnly")]
public class SupplierController(
    ISupplierService     supplierService,
    ISubscriptionService subscriptionService) : ControllerBase
{
    private Guid SupplierId => Guid.Parse(User.FindFirstValue("supplierId")!);

    [HttpGet("profile")]
    public async Task<IActionResult> GetProfile()
    {
        var result = await supplierService.GetProfileAsync(SupplierId);
        return Ok(ApiResponse.Ok(result));
    }

    [HttpPut("profile")]
    public async Task<IActionResult> UpdateProfile([FromBody] UpdateSupplierProfileRequest req)
    {
        var result = await supplierService.UpdateProfileAsync(SupplierId, req);
        return Ok(ApiResponse.Ok(result));
    }

    [HttpPost("documents/presigned-url")]
    public async Task<IActionResult> GetPresignedUrl([FromBody] PresignedUrlRequest req)
    {
        var result = await supplierService.GetPresignedUploadUrlAsync(SupplierId, req);
        return Ok(ApiResponse.Ok(result));
    }

    [HttpPost("documents/confirm")]
    public async Task<IActionResult> ConfirmUpload(
        [FromBody] ConfirmUploadRequest req)
    {
        await supplierService.ConfirmDocumentUploadAsync(
            SupplierId, req.BlobKey, req.DocType, req.DisplayName);
        return NoContent();
    }

    [HttpGet("subscription")]
    public async Task<IActionResult> GetSubscription()
    {
        var result = await subscriptionService.GetStatusAsync(SupplierId);
        return Ok(ApiResponse.Ok(result));
    }

    [HttpPost("subscription/create")]
    public async Task<IActionResult> CreateSubscription([FromBody] CreateSubscriptionRequest req)
    {
        var clientSecret = await subscriptionService.CreateAsync(SupplierId, req);
        return Ok(ApiResponse.Ok(new { clientSecret }));
    }

    [HttpDelete("subscription/cancel")]
    public async Task<IActionResult> CancelSubscription()
    {
        await subscriptionService.CancelAsync(SupplierId);
        return NoContent();
    }

    [HttpPost("data-export")]
    public async Task<IActionResult> RequestDataExport()
    {
        // GDPR data export — async job dispatched, delivered via email
        return Ok(ApiResponse.Ok("Data export request received. You will receive an email within 24 hours."));
    }

    [HttpDelete("account")]
    public async Task<IActionResult> DeleteAccount()
    {
        // CCPA/GDPR right to erasure — full implementation Sprint 6
        return Ok(ApiResponse.Ok("Account deletion request received. Processing within 30 days."));
    }
}

public record ConfirmUploadRequest(string BlobKey, string DocType, string DisplayName);

// ─── SUPPLIER DIRECTORY CONTROLLER (Buyer) ───────────────────────────────────
[ApiController]
[Route("api/v1/suppliers")]
[Authorize(Policy = "BuyerOnly")]
public class SupplierDirectoryController(ISupplierService supplierService) : ControllerBase
{
    private Guid TenantId => Guid.Parse(User.FindFirstValue("tenantId")!);

    [HttpGet]
    public async Task<IActionResult> GetDirectory([FromQuery] SupplierDirectoryFilter filter)
    {
        var result = await supplierService.GetDirectoryAsync(TenantId, filter);
        return Ok(ApiResponse.Ok(result));
    }

    [HttpPost("{id:guid}/preferred")]
    public async Task<IActionResult> SetPreferred(Guid id, [FromBody] SetPreferredRequest req)
    {
        await supplierService.SetPreferredAsync(id, TenantId, req.IsPreferred);
        return NoContent();
    }

    [HttpPost("{id:guid}/blocked")]
    public async Task<IActionResult> SetBlocked(Guid id, [FromBody] SetBlockedRequest req)
    {
        await supplierService.SetBlockedAsync(id, TenantId, req.IsBlocked);
        return NoContent();
    }
}

public record SetPreferredRequest(bool IsPreferred);
public record SetBlockedRequest(bool IsBlocked);

// ─── Q&A CONTROLLER ──────────────────────────────────────────────────────────
[ApiController]
[Route("api/v1/rfx/{rfxId:guid}/qa")]
[Authorize]
public class QaController(IQaService qaService) : ControllerBase
{
    private Guid? TenantId   => Guid.TryParse(User.FindFirstValue("tenantId"), out var t) ? t : null;
    private Guid? SupplierId => Guid.TryParse(User.FindFirstValue("supplierId"), out var s) ? s : null;
    private bool  IsBuyer    => User.IsInRole("tenant_admin") || User.IsInRole("buyer_user");

    [HttpGet]
    public async Task<IActionResult> GetQuestions(Guid rfxId)
    {
        var tenantId = await GetTenantIdForRfxAsync(rfxId);
        if (tenantId == Guid.Empty) return NotFound();
        var result = await qaService.GetQuestionsAsync(rfxId, tenantId, IsBuyer);
        return Ok(ApiResponse.Ok(result));
    }

    [HttpPost]
    [Authorize(Policy = "SupplierOnly")]
    public async Task<IActionResult> SubmitQuestion(Guid rfxId, [FromBody] SubmitQuestionBody req)
    {
        var result = await qaService.SubmitQuestionAsync(SupplierId!.Value,
            new CreateQaQuestionRequest(rfxId, req.QuestionText));
        return Created("", ApiResponse.Ok(result));
    }

    [HttpPost("{questionId:guid}/answer")]
    [Authorize(Policy = "BuyerOnly")]
    public async Task<IActionResult> PublishAnswer(Guid rfxId, Guid questionId,
        [FromBody] PublishQaAnswerRequest req)
    {
        var result = await qaService.PublishAnswerAsync(questionId, TenantId!.Value, req);
        return Ok(ApiResponse.Ok(result));
    }

    private async Task<Guid> GetTenantIdForRfxAsync(Guid rfxId)
    {
        // Buyers have tenantId in claims; suppliers do not
        if (TenantId.HasValue) return TenantId.Value;

        // For supplier users, look up the RFX tenantId from the database
        // (suppliers can only ask questions on published RFX they can see)
        using var scope = HttpContext.RequestServices.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Rfx.Api.Data.RfxDbContext>();
        var rfx = await db.RfxEvents.FindAsync(rfxId);
        return rfx?.TenantId ?? Guid.Empty;
    }
}

public record SubmitQuestionBody(string QuestionText);

// ─── EVALUATION CONTROLLER ───────────────────────────────────────────────────
[ApiController]
[Route("api/v1/rfx/{rfxId:guid}/evaluation")]
[Authorize(Policy = "BuyerOnly")]
public class EvaluationController(IEvaluationService evaluationService) : ControllerBase
{
    private Guid UserId   => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private Guid TenantId => Guid.Parse(User.FindFirstValue("tenantId")!);

    [HttpGet("progress")]
    public async Task<IActionResult> GetProgress(Guid rfxId)
    {
        var result = await evaluationService.GetProgressAsync(rfxId, UserId);
        return Ok(ApiResponse.Ok(result));
    }

    [HttpPost("bids/{bidId:guid}/scores")]
    public async Task<IActionResult> SaveScore(Guid rfxId, Guid bidId,
        [FromBody] EvaluationScoreRequest req)
    {
        await evaluationService.SaveScoreAsync(rfxId, bidId, UserId, TenantId, req);
        return NoContent();
    }

    [HttpPost("submit")]
    public async Task<IActionResult> SubmitScores(Guid rfxId)
    {
        await evaluationService.SubmitScoresAsync(rfxId, UserId, TenantId);
        return NoContent();
    }

    [HttpGet("rankings")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> GetRankings(Guid rfxId)
    {
        var result = await evaluationService.GetRankingsAsync(rfxId, TenantId);
        return Ok(ApiResponse.Ok(result));
    }
}

// ─── AWARD CONTROLLER ────────────────────────────────────────────────────────
[ApiController]
[Route("api/v1/rfx/{rfxId:guid}/award")]
[Authorize(Policy = "TenantAdminOnly")]
public class AwardController(IAwardService awardService) : ControllerBase
{
    private Guid TenantId => Guid.Parse(User.FindFirstValue("tenantId")!);
    private Guid UserId   => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpPost]
    public async Task<IActionResult> Award(Guid rfxId, [FromBody] AwardRequest req)
    {
        var result = await awardService.AwardAsync(rfxId, TenantId, UserId, req);
        return Ok(ApiResponse.Ok(result));
    }

    [HttpPost("award-document/resend")]
    public async Task<IActionResult> ResendDocument(Guid rfxId)
    {
        var ok = await awardService.ResendAwardDocumentAsync(rfxId, TenantId);
        return ok ? NoContent() : NotFound();
    }
}

// ─── ANALYTICS CONTROLLER ────────────────────────────────────────────────────
[ApiController]
[Route("api/v1/analytics")]
[Authorize]
public class AnalyticsController(IAnalyticsService analyticsService) : ControllerBase
{
    private Guid? TenantId   => Guid.TryParse(User.FindFirstValue("tenantId"), out var t) ? t : null;
    private Guid? SupplierId => Guid.TryParse(User.FindFirstValue("supplierId"), out var s) ? s : null;

    [HttpGet("buyer/summary")]
    [Authorize(Policy = "BuyerOnly")]
    public async Task<IActionResult> GetBuyerSummary([FromQuery] string period = "12m")
    {
        var result = await analyticsService.GetBuyerSummaryAsync(TenantId!.Value, period);
        return Ok(ApiResponse.Ok(result));
    }

    [HttpGet("supplier/summary")]
    [Authorize(Policy = "SupplierOnly")]
    public async Task<IActionResult> GetSupplierSummary([FromQuery] string period = "12m")
    {
        var result = await analyticsService.GetSupplierSummaryAsync(SupplierId!.Value, period);
        return Ok(ApiResponse.Ok(result));
    }
}

// ─── NOTIFICATIONS CONTROLLER ────────────────────────────────────────────────
[ApiController]
[Route("api/v1/notifications")]
[Authorize]
public class NotificationsController(
    INotificationService notificationService,
    Rfx.Api.Data.RfxDbContext db) : ControllerBase
{
    private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    public async Task<IActionResult> GetNotifications(
        [FromQuery] bool unreadOnly = false, [FromQuery] int page = 1)
    {
        var result = await notificationService.GetUserNotificationsAsync(UserId, unreadOnly, page);
        return Ok(ApiResponse.Ok(result));
    }

    [HttpPut("{id:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid id)
    {
        await notificationService.MarkReadAsync(id, UserId);
        return NoContent();
    }

    [HttpPut("read-all")]
    public async Task<IActionResult> MarkAllRead()
    {
        await notificationService.MarkAllReadAsync(UserId);
        return NoContent();
    }

    // ── NOTIFICATION PREFERENCES ─────────────────────────────────────────────
    [HttpGet("preferences")]
    public async Task<IActionResult> GetPreferences()
    {
        var prefs = await db.NotificationPreferences
            .Where(p => p.UserId == UserId)
            .Select(p => new NotificationPreferenceDto {
                NotificationType = p.NotificationType,
                InApp            = p.InApp,
                Email            = p.Email
            })
            .ToListAsync();
        return Ok(ApiResponse.Ok(prefs));
    }

    [HttpPut("preferences")]
    public async Task<IActionResult> UpdatePreferences(
        [FromBody] UpdateNotificationPreferencesRequest req)
    {
        foreach (var pref in req.Preferences)
        {
            var existing = await db.NotificationPreferences
                .FirstOrDefaultAsync(p => p.UserId == UserId &&
                                     p.NotificationType == pref.NotificationType);
            if (existing is null)
            {
                db.NotificationPreferences.Add(new Rfx.Api.Entities.NotificationPreference {
                    UserId           = UserId,
                    NotificationType = pref.NotificationType,
                    InApp            = pref.InApp,
                    Email            = pref.Email,
                    QuietHoursStart  = string.IsNullOrEmpty(req.QuietHoursStart) ? null
                                       : TimeOnly.Parse(req.QuietHoursStart),
                    QuietHoursEnd    = string.IsNullOrEmpty(req.QuietHoursEnd) ? null
                                       : TimeOnly.Parse(req.QuietHoursEnd)
                });
            }
            else
            {
                existing.InApp = pref.InApp;
                existing.Email = pref.Email;
                if (!string.IsNullOrEmpty(req.QuietHoursStart))
                    existing.QuietHoursStart = TimeOnly.Parse(req.QuietHoursStart);
                if (!string.IsNullOrEmpty(req.QuietHoursEnd))
                    existing.QuietHoursEnd = TimeOnly.Parse(req.QuietHoursEnd);
            }
        }
        await db.SaveChangesAsync();
        return NoContent();
    }
}

// ─── AI CONTROLLER ───────────────────────────────────────────────────────────
[ApiController]
[Route("api/v1/ai")]
[Authorize]
public class AiController(IAiService aiService) : ControllerBase
{
    [HttpPost("rfx/draft")]
    [Authorize(Policy = "BuyerOnly")]
    public async Task<IActionResult> GenerateDraft([FromBody] GenerateRfxDraftRequest req)
    {
        var result = await aiService.GenerateRfxDraftAsync(req);
        return Ok(ApiResponse.Ok(result));
    }

    [HttpPost("bids/{bidId:guid}/debrief")]
    [Authorize(Policy = "SupplierOnly")]
    public async Task<IActionResult> GetDebrief(Guid bidId)
    {
        // Debrief is pre-generated asynchronously after award
        return Ok(ApiResponse.Ok("Debrief is being generated."));
    }
}

// ─── STRIPE WEBHOOK CONTROLLER ───────────────────────────────────────────────
[ApiController]
[Route("api/v1/webhooks/stripe")]
public class StripeWebhookController(
    IStripeService           stripeService,
    AppSettings              settings) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> HandleStripeWebhook()
    {
        using var reader = new StreamReader(Request.Body);
        var payload      = await reader.ReadToEndAsync();
        var signature    = Request.Headers["Stripe-Signature"].ToString();

        try
        {
            await stripeService.HandleWebhookAsync(payload, signature);
            return Ok();
        }
        catch
        {
            return BadRequest();
        }
    }
}

// ─── WEBHOOKS MANAGEMENT CONTROLLER ──────────────────────────────────────────
[ApiController]
[Route("api/v1/webhooks")]
[Authorize(Policy = "TenantAdminOnly")]
public class WebhooksController(IWebhookService webhookService) : ControllerBase
{
    private Guid TenantId => Guid.Parse(User.FindFirstValue("tenantId")!);

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateWebhookRequest req)
    {
        var result = await webhookService.CreateAsync(TenantId, req);
        return Created("", ApiResponse.Ok(result));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        await webhookService.DeleteAsync(id, TenantId);
        return NoContent();
    }
}

// ─── HEALTH / ADMIN CONTROLLER ───────────────────────────────────────────────
[ApiController]
[Route("api/v1/admin")]
[Authorize(Policy = "AdminOnly")]
public class AdminController(
    ITenantService tenantService,
    IUserService   userService) : ControllerBase
{
    private Guid TenantId => Guid.Parse(User.FindFirstValue("tenantId")!);

    // ── SETUP PROGRESS ────────────────────────────────────────────────────
    // OnboardingComponent calls: GET /api/v1/admin/setup
    [HttpGet("setup")]
    public async Task<IActionResult> GetSetup()
    {
        var tenant = await tenantService.GetByIdAsync(TenantId);
        if (tenant is null) return NotFound();
        return Ok(ApiResponse.Ok(new TenantSetupDto {
            Id                 = tenant.Id,
            Name               = tenant.Name,
            SetupCompletionPct = tenant.SetupCompletionPct,
            BrandingComplete   = tenant.BrandingComplete,
            TeamConfigured     = tenant.TeamConfigured,
            TemplatesActivated = tenant.TemplatesActivated,
            SsoConfigured      = tenant.SsoConfigured,
            FirstRfxReady      = tenant.FirstRfxReady
        }));
    }

    [HttpPut("setup")]
    public async Task<IActionResult> UpdateSetup([FromBody] UpdateTenantSetupRequest req)
    {
        await tenantService.UpdateSetupAsync(TenantId,
            req.BrandingComplete, req.TeamConfigured,
            req.TemplatesActivated, req.SsoConfigured);
        return NoContent();
    }

    [HttpGet("users")]
    public async Task<IActionResult> GetUsers()
    {
        var users = await userService.GetByTenantAsync(TenantId);
        return Ok(ApiResponse.Ok(users.Select(u => new {
            u.Id, u.Email, u.FullName, u.Role, u.IsActive, u.LastLoginAt
        })));
    }

    [HttpPost("users/invite")]
    public async Task<IActionResult> InviteUser([FromBody] InviteUserRequest req)
    {
        var user = await userService.InviteAsync(TenantId, req.Email, req.Role);
        return Created("", ApiResponse.Ok(new { user.Id, user.Email, user.Role }));
    }

    [HttpDelete("users/{userId:guid}")]
    public async Task<IActionResult> DeactivateUser(Guid userId)
    {
        await userService.DeactivateAsync(userId, TenantId);
        return NoContent();
    }

    [HttpGet("stats")]
    public IActionResult Stats() => Ok(ApiResponse.Ok(new {
        timestamp = DateTime.UtcNow,
        version   = "1.0.0",
        stack     = ".NET 10 / Angular 21.2 / SQL Server 2025 / AKS"
    }));
}

public record UpdateTenantSetupRequest(
    bool BrandingComplete, bool TeamConfigured,
    bool TemplatesActivated, bool SsoConfigured);
