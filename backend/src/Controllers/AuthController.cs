using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using Rfx.Api.DTOs;
using Rfx.Api.Services;

namespace Rfx.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public class AuthController(IAuthService authService) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        var result = await authService.LoginAsync(req);
        if (!result.Success)
            return Unauthorized(ApiResponse.Fail(result.Error!));

        SetRefreshTokenCookie(result.RefreshToken!);
        return Ok(ApiResponse.Ok(new { result.AccessToken, result.User }));
    }

    [HttpPost("register/supplier")]
    [AllowAnonymous]
    public async Task<IActionResult> RegisterSupplier([FromBody] RegisterSupplierRequest req)
    {
        var result = await authService.RegisterSupplierAsync(req);
        if (!result.Success)
            return Conflict(ApiResponse.Fail(result.Error!));

        SetRefreshTokenCookie(result.RefreshToken!);
        return Created("", ApiResponse.Ok(new { result.AccessToken, result.User }));
    }

    [HttpPost("register/tenant")]
    [AllowAnonymous]
    public async Task<IActionResult> RegisterTenant([FromBody] RegisterTenantRequest req)
    {
        var result = await authService.RegisterTenantAsync(req);
        if (!result.Success)
            return Conflict(ApiResponse.Fail(result.Error!));

        SetRefreshTokenCookie(result.RefreshToken!);
        return Created("", ApiResponse.Ok(new { result.AccessToken, result.User }));
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<IActionResult> Refresh()
    {
        var refreshToken = Request.Cookies["refresh_token"];
        if (string.IsNullOrEmpty(refreshToken))
            return Unauthorized(ApiResponse.Fail("No refresh token."));

        var result = await authService.RefreshTokenAsync(refreshToken);
        if (!result.Success)
        {
            Response.Cookies.Delete("refresh_token");
            return Unauthorized(ApiResponse.Fail(result.Error!));
        }

        SetRefreshTokenCookie(result.RefreshToken!);
        return Ok(ApiResponse.Ok(new { result.AccessToken, result.User }));
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await authService.LogoutAsync(userId);
        Response.Cookies.Delete("refresh_token");
        return NoContent();
    }

    [HttpPut("password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest req)
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var ok     = await authService.ChangePasswordAsync(userId, req);
        return ok ? NoContent() : BadRequest(ApiResponse.Fail("Current password is incorrect."));
    }

    [HttpPost("password-reset/request")]
    [AllowAnonymous]
    public async Task<IActionResult> RequestReset([FromBody] PasswordResetRequest req)
    {
        await authService.RequestPasswordResetAsync(req.Email);
        return Ok(ApiResponse.Ok("If that email exists, a reset link has been sent."));
    }

    [HttpPost("password-reset/confirm")]
    [AllowAnonymous]
    public async Task<IActionResult> ConfirmReset([FromBody] ResetPasswordRequest req)
    {
        var ok = await authService.ResetPasswordAsync(req);
        return ok ? NoContent() : BadRequest(ApiResponse.Fail("Invalid or expired reset token."));
    }

    [HttpGet("verify-email")]
    [AllowAnonymous]
    public async Task<IActionResult> VerifyEmail([FromQuery] string token)
    {
        var ok = await authService.VerifyEmailAsync(token);
        return ok ? Ok(ApiResponse.Ok("Email verified."))
                  : BadRequest(ApiResponse.Fail("Invalid verification token."));
    }

    private void SetRefreshTokenCookie(string token) =>
        Response.Cookies.Append("refresh_token", token, new CookieOptions {
            HttpOnly  = true,
            Secure    = true,
            SameSite  = SameSiteMode.Strict,
            Expires   = DateTimeOffset.UtcNow.AddDays(7)
        });
}

[ApiController]
[Route("api/v1/rfx")]
[Authorize]
public class RfxController(IRfxService rfxService) : ControllerBase
{
    private Guid TenantId => Guid.Parse(User.FindFirstValue("tenantId")!);
    private Guid UserId   => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    [Authorize(Policy = "BuyerOnly")]
    public async Task<IActionResult> GetAll([FromQuery] RfxListFilter filter)
    {
        var result = await rfxService.GetAllAsync(TenantId, filter);
        return Ok(ApiResponse.Ok(result));
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = "BuyerOnly")]
    public async Task<IActionResult> GetById(Guid id)
    {
        var result = await rfxService.GetByIdAsync(id, TenantId);
        return result is null ? NotFound() : Ok(ApiResponse.Ok(result));
    }

    [HttpPost]
    [Authorize(Policy = "BuyerOnly")]
    public async Task<IActionResult> Create([FromBody] CreateRfxRequest req)
    {
        var result = await rfxService.CreateAsync(TenantId, UserId, req);
        return Created($"/api/v1/rfx/{result.Id}", ApiResponse.Ok(result));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = "BuyerOnly")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateRfxRequest req)
    {
        var result = await rfxService.UpdateAsync(id, TenantId, req);
        return Ok(ApiResponse.Ok(result));
    }

    [HttpPost("{id:guid}/publish")]
    [Authorize(Policy = "BuyerOnly")]
    public async Task<IActionResult> Publish(Guid id)
    {
        var result = await rfxService.PublishAsync(id, TenantId, UserId);
        return Ok(ApiResponse.Ok(result));
    }

    [HttpPost("{id:guid}/qa/open")]
    [Authorize(Policy = "BuyerOnly")]
    public async Task<IActionResult> OpenQa(Guid id)
    {
        var result = await rfxService.OpenQaAsync(id, TenantId, UserId);
        return Ok(ApiResponse.Ok(result));
    }

    [HttpPost("{id:guid}/qa/close")]
    [Authorize(Policy = "BuyerOnly")]
    public async Task<IActionResult> CloseQa(Guid id)
    {
        var result = await rfxService.CloseQaAsync(id, TenantId, UserId);
        return Ok(ApiResponse.Ok(result));
    }

    [HttpPost("{id:guid}/evaluation")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> MoveToEvaluation(Guid id)
    {
        var result = await rfxService.MoveToEvaluationAsync(id, TenantId, UserId);
        return Ok(ApiResponse.Ok(result));
    }

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Cancel(Guid id, [FromBody] CancelRfxRequest req)
    {
        var result = await rfxService.CancelAsync(id, TenantId, UserId, req.Reason);
        return Ok(ApiResponse.Ok(result));
    }

    // ── AI DRAFT GENERATION ────────────────────────────────────────────────
    // RfxWizardComponent calls: POST /api/v1/rfx/{id}/generate-draft
    [HttpPost("{id:guid}/generate-draft")]
    public async Task<IActionResult> GenerateDraft(Guid id,
        [FromBody] GenerateRfxDraftRequest req,
        [FromServices] IAiService aiService)
    {
        var rfx = await rfxService.GetByIdAsync(id, TenantId);
        if (rfx is null)
            return NotFound(ApiResponse.Fail("RFX not found."));
        var draft = await aiService.GenerateRfxDraftAsync(req);
        return Ok(ApiResponse.Ok(draft));
    }
}

[ApiController]
[Route("api/v1/marketplace")]
public class MarketplaceController(IMarketplaceService marketplace) : ControllerBase
{
    private Guid? SupplierId => User.Identity?.IsAuthenticated == true
        ? Guid.TryParse(User.FindFirstValue("supplierId"), out var id) ? id : null
        : null;

    [HttpGet("opportunities")]
    [AllowAnonymous]
    public async Task<IActionResult> GetOpportunities([FromQuery] MarketplaceFilter filter)
    {
        // GetOpportunitiesAsync returns a ValueTuple — System.Text.Json only
        // serializes properties, not the public fields a ValueTuple actually has,
        // so returning it directly serialized to "{}" and the frontend received
        // neither items nor total. Project it into a named shape instead.
        var (items, total) = await marketplace.GetOpportunitiesAsync(SupplierId, filter);
        return Ok(ApiResponse.Ok(new { items, total }));
    }

    [HttpGet("opportunities/{id:guid}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetOpportunity(Guid id)
    {
        var result = await marketplace.GetOpportunityDetailAsync(id, SupplierId);
        return result is null ? NotFound() : Ok(ApiResponse.Ok(result));
    }

    [HttpPost("opportunities/{id:guid}/watchlist")]
    [Authorize(Policy = "SupplierOnly")]
    public async Task<IActionResult> AddToWatchlist(Guid id)
    {
        await marketplace.AddToWatchlistAsync(id, SupplierId!.Value);
        return NoContent();
    }

    [HttpDelete("opportunities/{id:guid}/watchlist")]
    [Authorize(Policy = "SupplierOnly")]
    public async Task<IActionResult> RemoveFromWatchlist(Guid id)
    {
        await marketplace.RemoveFromWatchlistAsync(id, SupplierId!.Value);
        return NoContent();
    }

    [HttpGet("watchlist")]
    [Authorize(Policy = "SupplierOnly")]
    public async Task<IActionResult> GetWatchlist()
    {
        var result = await marketplace.GetWatchlistAsync(SupplierId!.Value);
        return Ok(ApiResponse.Ok(result));
    }
}

[ApiController]
[Route("api/v1/bids")]
[Authorize(Policy = "SupplierOnly")]
public class BidController(IBidService bidService) : ControllerBase
{
    private Guid SupplierId => Guid.Parse(User.FindFirstValue("supplierId")!);

    [HttpGet]
    public async Task<IActionResult> GetMyBids([FromQuery] string? status)
    {
        var result = await bidService.GetBySupplierAsync(SupplierId, status);
        return Ok(ApiResponse.Ok(result));
    }

    [HttpPost]
    public async Task<IActionResult> CreateBid([FromBody] CreateBidRequest req)
    {
        var result = await bidService.CreateAsync(SupplierId, req.RfxId);
        return Created($"/api/v1/bids/{result.Id}", ApiResponse.Ok(result));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id)
    {
        var result = await bidService.GetByIdAsync(id, SupplierId);
        return result is null ? NotFound() : Ok(ApiResponse.Ok(result));
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> UpdateBid(Guid id, [FromBody] UpdateBidRequest req)
    {
        var result = await bidService.UpdateAsync(id, SupplierId, req);
        return Ok(ApiResponse.Ok(result));
    }

    [HttpPost("{id:guid}/submit")]
    public async Task<IActionResult> SubmitBid(Guid id)
    {
        var result = await bidService.SubmitAsync(id, SupplierId);
        return Ok(ApiResponse.Ok(result));
    }

    [HttpPost("{id:guid}/withdraw")]
    public async Task<IActionResult> WithdrawBid(Guid id, [FromBody] WithdrawBidRequest req)
    {
        await bidService.WithdrawAsync(id, SupplierId, req.Reason);
        return NoContent();
    }

    [HttpGet("{id:guid}/strength-score")]
    public async Task<IActionResult> GetStrengthScore(Guid id)
    {
        var result = await bidService.ComputeStrengthScoreAsync(id, SupplierId);
        return Ok(ApiResponse.Ok(result));
    }
}

// ─── SHARED RESPONSE ENVELOPE ─────────────────────────────────────────────────
public record ApiResponse<T>(bool Success, T? Data, string? Error)
{
    public static ApiResponse<T> Ok(T data)       => new(true,  data,  null);
    public static ApiResponse<T> Fail(string err) => new(false, default, err);
}

public static class ApiResponse
{
    public static ApiResponse<T>      Ok<T>(T data)      => ApiResponse<T>.Ok(data);
    public static ApiResponse<string> Ok(string msg)      => ApiResponse<string>.Ok(msg);
    public static ApiResponse<string> Fail(string error)  => ApiResponse<string>.Fail(error);
}
