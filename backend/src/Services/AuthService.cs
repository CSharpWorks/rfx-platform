using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Rfx.Api.Configuration;
using Rfx.Api.Data;
using Rfx.Api.DTOs;
using Rfx.Api.Entities;

namespace Rfx.Api.Services;

public interface IAuthService
{
    Task<AuthResult> LoginAsync(LoginRequest request);
    Task<AuthResult> RegisterSupplierAsync(RegisterSupplierRequest request);
    Task<AuthResult> RegisterTenantAsync(RegisterTenantRequest request);
    Task<AuthResult> RefreshTokenAsync(string refreshToken);
    Task LogoutAsync(Guid userId);
    Task<bool> ChangePasswordAsync(Guid userId, ChangePasswordRequest request);
    Task<bool> RequestPasswordResetAsync(string email);
    Task<bool> ResetPasswordAsync(ResetPasswordRequest request);
    Task<bool> VerifyEmailAsync(string token);
}

public class AuthService(
    RfxDbContext db,
    JwtSettings          jwtSettings,
    IEmailService        emailService,
    ILogger<AuthService> logger) : IAuthService
{
    private const int  MaxFailedAttempts  = 5;
    private const int  LockoutMinutes     = 30;
    private const int  AccessTokenMinutes = 15;
    private const int  RefreshTokenDays   = 7;

    // ── LOGIN ─────────────────────────────────────────────────────────────────
    public async Task<AuthResult> LoginAsync(LoginRequest req)
    {
        // TenantContextMiddleware sets SESSION_CONTEXT('UserRole') = 'public_guest'
        // for this anonymous request, but core.Users has an RLS filter predicate
        // keyed on SESSION_CONTEXT('TenantId'). We can't know the caller's tenant
        // before we've found their account by email — that's exactly what login is
        // for — so elevate to the predicate's built-in cross-tenant bypass for this
        // lookup. This does not widen what the *caller* can do; it only lets the
        // pre-authentication credential check see the row it needs to verify.
        await SetBypassSessionContextAsync();

        var user = await db.Users
            .Include(u => u.Tenant)
            .Include(u => u.Supplier)
            .FirstOrDefaultAsync(u => u.Email == req.Email.ToLower());

        if (user is null || !user.IsActive)
            return AuthResult.Fail("Invalid email or password.");

        // Brute force check
        if (user.LockoutUntil.HasValue && user.LockoutUntil > DateTime.UtcNow)
            return AuthResult.Fail($"Account locked. Try again after {user.LockoutUntil:HH:mm} UTC.");

        // Verify password
        if (string.IsNullOrEmpty(user.PasswordHash) ||
            !BCrypt.Net.BCrypt.Verify(req.Password, user.PasswordHash))
        {
            user.FailedLoginAttempts++;
            if (user.FailedLoginAttempts >= MaxFailedAttempts)
            {
                user.LockoutUntil = DateTime.UtcNow.AddMinutes(LockoutMinutes);
                logger.LogWarning("Account locked for user {Email} after {Attempts} failed attempts",
                    user.Email, user.FailedLoginAttempts);
            }
            await db.SaveChangesAsync();
            return AuthResult.Fail("Invalid email or password.");
        }

        // Success — reset counters
        user.FailedLoginAttempts = 0;
        user.LockoutUntil        = null;
        user.LastLoginAt         = DateTime.UtcNow;

        var (accessToken, refreshToken) = await GenerateTokensAsync(user);
        await db.SaveChangesAsync();

        return AuthResult.Ok(accessToken, refreshToken, BuildUserDto(user));
    }

    // ── REGISTER SUPPLIER ─────────────────────────────────────────────────────
    public async Task<AuthResult> RegisterSupplierAsync(RegisterSupplierRequest req)
    {
        if (await db.Users.AnyAsync(u => u.Email == req.Email.ToLower()))
            return AuthResult.Fail("An account with this email already exists.");

        // Create supplier profile
        var supplier = new SupplierProfile {
            CompanyName = req.CompanyName.Trim(),
        };
        db.SupplierProfiles.Add(supplier);

        // Create user
        var verificationToken = GenerateSecureToken();
        var user = new User {
            Email                  = req.Email.ToLower().Trim(),
            FullName               = req.FullName.Trim(),
            PasswordHash           = BCrypt.Net.BCrypt.HashPassword(req.Password, workFactor: 12),
            Role                   = "free_account",
            SupplierId             = supplier.Id,
            EmailVerificationToken = verificationToken,
            TermsAcceptedAt        = DateTime.UtcNow
        };
        db.Users.Add(user);

        // Link supplier to user as OWNER team member
        db.SupplierTeamMembers.Add(new SupplierTeamMember {
            SupplierId = supplier.Id,
            UserId     = user.Id,
            TeamRole   = "OWNER"
        });

        // Default notification preferences
        foreach (var type in NotificationTypes.All)
        {
            db.NotificationPreferences.Add(new NotificationPreference {
                UserId           = user.Id,
                NotificationType = type,
                InApp            = true,
                Email            = true,
                QuietHoursStart  = new TimeOnly(22, 0),
                QuietHoursEnd    = new TimeOnly(8,  0)
            });
        }

        await db.SaveChangesAsync();

        // Send verification email (non-blocking)
        _ = emailService.SendEmailVerificationAsync(user.Email, verificationToken);

        var (accessToken, refreshToken) = await GenerateTokensAsync(user);
        await db.SaveChangesAsync();

        return AuthResult.Ok(accessToken, refreshToken, BuildUserDto(user));
    }

    // ── REGISTER ENTERPRISE TENANT ────────────────────────────────────────────
    // Self-serve buyer/enterprise signup: creates a real Tenant + tenant_admin
    // User and logs them in immediately — no "contact sales" step, no manual
    // approval, no dummy/mock session.
    public async Task<AuthResult> RegisterTenantAsync(RegisterTenantRequest req)
    {
        if (await db.Users.AnyAsync(u => u.Email == req.Email.ToLower()))
            return AuthResult.Fail("An account with this email already exists.");

        var tenant = new Tenant {
            Name = req.CompanyName.Trim(),
            Slug = await GenerateUniqueTenantSlugAsync(req.CompanyName)
        };
        db.Tenants.Add(tenant);

        var verificationToken = GenerateSecureToken();
        var user = new User {
            Email                  = req.Email.ToLower().Trim(),
            FullName               = req.FullName.Trim(),
            PasswordHash           = BCrypt.Net.BCrypt.HashPassword(req.Password, workFactor: 12),
            Role                   = "tenant_admin",
            Tenant                 = tenant,
            EmailVerificationToken = verificationToken,
            TermsAcceptedAt        = DateTime.UtcNow
        };
        db.Users.Add(user);

        // Keep one physical connection open for the rest of this method. SQL Server
        // resets SESSION_CONTEXT via sp_reset_connection whenever a pooled connection
        // is reacquired, so setting it below and then letting EF close/reopen the
        // connection for the next SaveChangesAsync would silently lose it — and the
        // RLS filter on core.Users would then hide the row from the UPDATE that
        // follows, saving 0 rows instead of 1.
        await db.Database.OpenConnectionAsync();
        try
        {
            await db.SaveChangesAsync();

            // The request arrived with no tenant session context (anonymous signup),
            // but core.Users has an RLS filter predicate keyed on SESSION_CONTEXT('TenantId').
            // Without updating it here, the row we just inserted for the new tenant is
            // invisible to this session and the refresh-token UPDATE below silently
            // matches zero rows. Set it to the tenant/user we just created.
            await db.Database.ExecuteSqlRawAsync(
                "EXEC core.SetSessionContext @TenantId, @UserId, @UserRole, @SupplierId",
                new SqlParameter("@TenantId",   tenant.Id),
                new SqlParameter("@UserId",     user.Id),
                new SqlParameter("@UserRole",   "tenant_admin"),
                new SqlParameter("@SupplierId", DBNull.Value));

            // Send verification email (non-blocking)
            _ = emailService.SendEmailVerificationAsync(user.Email, verificationToken);

            var (accessToken, refreshToken) = await GenerateTokensAsync(user);
            await db.SaveChangesAsync();

            return AuthResult.Ok(accessToken, refreshToken, BuildUserDto(user));
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    // ── REFRESH TOKEN ─────────────────────────────────────────────────────────
    public async Task<AuthResult> RefreshTokenAsync(string refreshToken)
    {
        // Same cross-tenant bypass as LoginAsync — see comment there. The caller's
        // tenant isn't known until we've resolved which user this refresh token
        // belongs to.
        await SetBypassSessionContextAsync();

        var hash = HashToken(refreshToken);
        var user = await db.Users
            .Include(u => u.Tenant)
            .Include(u => u.Supplier)
            .FirstOrDefaultAsync(u =>
                u.RefreshTokenHash   == hash &&
                u.RefreshTokenExpiry  > DateTime.UtcNow &&
                u.IsActive);

        if (user is null)
            return AuthResult.Fail("Invalid or expired refresh token.");

        var (accessToken, newRefreshToken) = await GenerateTokensAsync(user);
        await db.SaveChangesAsync();

        return AuthResult.Ok(accessToken, newRefreshToken, BuildUserDto(user));
    }

    // ── LOGOUT ────────────────────────────────────────────────────────────────
    public async Task LogoutAsync(Guid userId)
    {
        var user = await db.Users.FindAsync(userId);
        if (user is null) return;
        user.RefreshTokenHash   = null;
        user.RefreshTokenExpiry = null;
        await db.SaveChangesAsync();
    }

    // ── CHANGE PASSWORD ───────────────────────────────────────────────────────
    public async Task<bool> ChangePasswordAsync(Guid userId, ChangePasswordRequest req)
    {
        var user = await db.Users.FindAsync(userId);
        if (user is null || string.IsNullOrEmpty(user.PasswordHash)) return false;

        if (!BCrypt.Net.BCrypt.Verify(req.CurrentPassword, user.PasswordHash)) return false;

        user.PasswordHash   = BCrypt.Net.BCrypt.HashPassword(req.NewPassword, workFactor: 12);
        user.TokenVersion++;  // Invalidate all existing JWTs
        await db.SaveChangesAsync();
        return true;
    }

    // ── PASSWORD RESET ────────────────────────────────────────────────────────
    public async Task<bool> RequestPasswordResetAsync(string email)
    {
        await SetBypassSessionContextAsync(); // See LoginAsync — anonymous, cross-tenant lookup
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email.ToLower());
        if (user is null) return true; // Silent — don't reveal whether email exists

        user.PasswordResetToken  = GenerateSecureToken();
        user.PasswordResetExpiry = DateTime.UtcNow.AddHours(2);
        await db.SaveChangesAsync();

        _ = emailService.SendPasswordResetAsync(user.Email, user.PasswordResetToken);
        return true;
    }

    public async Task<bool> ResetPasswordAsync(ResetPasswordRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.NewPassword) || req.NewPassword.Length < 8)
            throw new RfxValidationException("Password must be at least 8 characters.");

        await SetBypassSessionContextAsync(); // See LoginAsync — anonymous, cross-tenant lookup
        var user = await db.Users.FirstOrDefaultAsync(u =>
            u.PasswordResetToken  == req.Token &&
            u.PasswordResetExpiry  > DateTime.UtcNow);

        if (user is null) return false;

        user.PasswordHash        = BCrypt.Net.BCrypt.HashPassword(req.NewPassword, workFactor: 12);
        user.PasswordResetToken  = null;
        user.PasswordResetExpiry = null;
        user.TokenVersion++;
        await db.SaveChangesAsync();
        return true;
    }

    // ── EMAIL VERIFY ──────────────────────────────────────────────────────────
    public async Task<bool> VerifyEmailAsync(string token)
    {
        await SetBypassSessionContextAsync(); // See LoginAsync — anonymous, cross-tenant lookup
        var user = await db.Users.FirstOrDefaultAsync(u => u.EmailVerificationToken == token);
        if (user is null) return false;

        user.EmailVerified           = true;
        user.EmailVerificationToken  = null;
        await db.SaveChangesAsync();
        return true;
    }

    // ── PRIVATE HELPERS ───────────────────────────────────────────────────────

    // Elevates this request's SQL Server SESSION_CONTEXT to the 'rfx_admin'
    // bypass baked into the RLS predicates, for the handful of anonymous auth flows
    // that must look up a user before we know which tenant they belong to.
    private Task SetBypassSessionContextAsync() =>
        db.Database.ExecuteSqlRawAsync(
            "EXEC core.SetSessionContext @TenantId, @UserId, @UserRole, @SupplierId",
            new SqlParameter("@TenantId",   DBNull.Value),
            new SqlParameter("@UserId",     DBNull.Value),
            new SqlParameter("@UserRole",   "rfx_admin"),
            new SqlParameter("@SupplierId", DBNull.Value));

    private async Task<(string Access, string Refresh)> GenerateTokensAsync(User user)
    {
        var claims = new List<Claim> {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Email,          user.Email),
            new(ClaimTypes.Role,           user.Role),
            new("tokenVersion",            user.TokenVersion.ToString()),
        };

        if (user.TenantId.HasValue)
            claims.Add(new("tenantId", user.TenantId.Value.ToString()));
        if (user.SupplierId.HasValue)
            claims.Add(new("supplierId", user.SupplierId.Value.ToString()));

        var key    = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.Secret));
        var creds  = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expiry = DateTime.UtcNow.AddMinutes(AccessTokenMinutes);

        var token = new JwtSecurityToken(
            issuer:   jwtSettings.Issuer,
            audience: jwtSettings.Audience,
            claims:   claims,
            expires:  expiry,
            signingCredentials: creds);

        var accessToken   = new JwtSecurityTokenHandler().WriteToken(token);
        var refreshToken  = GenerateSecureToken();

        user.RefreshTokenHash   = HashToken(refreshToken);
        user.RefreshTokenExpiry = DateTime.UtcNow.AddDays(RefreshTokenDays);

        return (accessToken, refreshToken);
    }

    private async Task<string> GenerateUniqueTenantSlugAsync(string companyName)
    {
        var baseSlug = string.Concat(companyName.Trim().ToLower()
            .Select(c => char.IsLetterOrDigit(c) ? c : '-'));
        while (baseSlug.Contains("--")) baseSlug = baseSlug.Replace("--", "-");
        baseSlug = baseSlug.Trim('-');
        if (string.IsNullOrEmpty(baseSlug)) baseSlug = "tenant";

        var slug   = baseSlug;
        var suffix = 1;
        while (await db.Tenants.AnyAsync(t => t.Slug == slug))
            slug = $"{baseSlug}-{++suffix}";

        return slug;
    }

    private static string GenerateSecureToken()
        => Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
                  .Replace("+", "-").Replace("/", "_").TrimEnd('=');

    private static string HashToken(string token)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToHexString(bytes).ToLower();
    }

    private static UserDto BuildUserDto(User user) => new() {
        Id         = user.Id,
        Email      = user.Email,
        FullName   = user.FullName,
        Role       = user.Role,
        TenantId   = user.TenantId,
        SupplierId = user.SupplierId,
        TenantName = user.Tenant?.Name,
        CompanyName= user.Supplier?.CompanyName,
        SubscriptionTier = user.Supplier?.SubscriptionTier
    };
}

// ─── STATIC CONSTANTS ─────────────────────────────────────────────────────────
public static class NotificationTypes
{
    public static readonly string[] All = [
        "MATCH_ALERT", "BID_SUBMITTED", "QA_ANSWER", "DEADLINE_REMINDER",
        "AWARD_NOTIFICATION", "DOCUMENT_EXPIRING", "PAYMENT_FAILED",
        "DOCUMENT_SCAN_FAILED", "ADDENDUM_PUBLISHED"
    ];
}
