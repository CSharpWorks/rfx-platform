using System.Security.Claims;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Rfx.Api.Data;

namespace Rfx.Api.Middleware;

/// <summary>
/// Sets SQL Server session context variables on every authenticated request.
/// These variables are used by Row-Level Security policies to enforce
/// tenant isolation and blind evaluation at the database layer.
/// </summary>
public class TenantContextMiddleware(RequestDelegate next, ILogger<TenantContextMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context, RfxDbContext db)
    {
        // Keep one physical connection open for the whole request. SQL Server resets
        // SESSION_CONTEXT via sp_reset_connection whenever a pooled connection is
        // reacquired, so setting it below and then letting EF open/close a fresh
        // connection for each later query in this request would silently lose it —
        // and every RLS policy keyed on SESSION_CONTEXT would then see none of it.
        await db.Database.OpenConnectionAsync();
        try
        {
            try
            {
                if (context.User.Identity?.IsAuthenticated == true)
                {
                    // Authenticated request — set full session context from JWT claims
                    var tenantId = context.User.FindFirstValue("tenantId");
                    var userId   = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
                    var role     = context.User.FindFirstValue(ClaimTypes.Role);

                    if (!string.IsNullOrEmpty(userId))
                    {
                        var supplierIdStr = context.User.FindFirstValue("supplierId");
                        object supplierIdParam = supplierIdStr is not null &&
                            Guid.TryParse(supplierIdStr, out var sid)
                            ? sid : DBNull.Value;

                        await db.Database.ExecuteSqlRawAsync(
                            "EXEC core.SetSessionContext @TenantId, @UserId, @UserRole, @SupplierId",
                            new SqlParameter("@TenantId", string.IsNullOrEmpty(tenantId)
                                ? DBNull.Value : Guid.Parse(tenantId)),
                            new SqlParameter("@UserId",   Guid.Parse(userId)),
                            new SqlParameter("@UserRole", role ?? "free_account"),
                            new SqlParameter("@SupplierId", supplierIdParam)
                        );
                    }
                }
                else
                {
                    // Unauthenticated request (public marketplace browse, login,
                    // registration) — set 'public_guest' role so fn_RLS_RfxTenant
                    // allows reading published public RFX events. Auth flows that
                    // need to look up a user across tenants before login succeeds
                    // (LoginAsync, password reset, email verify) elevate this
                    // themselves via the 'rfx_admin' bypass in the RLS
                    // predicate — that is by design, not a leak, since these
                    // lookups are inherently cross-tenant until authentication
                    // establishes which tenant the caller belongs to.
                    await db.Database.ExecuteSqlRawAsync(
                        "EXEC core.SetSessionContext @TenantId, @UserId, @UserRole, @SupplierId",
                        new SqlParameter("@TenantId",   DBNull.Value),
                        new SqlParameter("@UserId",     DBNull.Value),
                        new SqlParameter("@UserRole",   "public_guest"),
                        new SqlParameter("@SupplierId", DBNull.Value)
                    );
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to set SQL Server session context");
            }

            await next(context);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}

/// <summary>
/// Adds a unique X-Request-Id header to every response for tracing.
/// </summary>
public class RequestIdMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var requestId = Guid.NewGuid().ToString("N")[..16];
        context.Response.Headers["X-Request-Id"] = requestId;
        context.Items["RequestId"] = requestId;
        await next(context);
    }
}

/// <summary>
/// Writes significant actions to audit.AuditLog after the request completes.
/// </summary>
public class AuditMiddleware(RequestDelegate next)
{
    private static readonly HashSet<string> AuditedMethods = ["POST", "PUT", "PATCH", "DELETE"];

    public async Task InvokeAsync(HttpContext context, RfxDbContext db)
    {
        await next(context);

        if (!AuditedMethods.Contains(context.Request.Method)) return;
        if (context.Response.StatusCode >= 500) return;
        if (context.User.Identity?.IsAuthenticated != true) return;

        var actorId  = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var tenantId = context.User.FindFirstValue("tenantId");
        var path     = context.Request.Path.Value ?? "";

        // Only audit significant resource paths
        if (!path.StartsWith("/api/")) return;

        try
        {
            // Capture any pending EF change diffs before adding the audit entry
            var diffs = db.CaptureAuditChanges();
            var firstDiff = diffs.FirstOrDefault();

            db.AuditLogs.Add(new Entities.AuditLog {
                ActorId      = string.IsNullOrEmpty(actorId)   ? null : Guid.Parse(actorId),
                TenantId     = string.IsNullOrEmpty(tenantId)  ? null : Guid.Parse(tenantId),
                Action       = $"{context.Request.Method} {context.Response.StatusCode}",
                ResourceType = firstDiff != default ? firstDiff.EntityType
                               : path.Split('/').ElementAtOrDefault(3) ?? "unknown",
                ResourceId   = firstDiff != default ? firstDiff.EntityId
                               : path.Split('/').ElementAtOrDefault(4),
                OldValues    = firstDiff != default ? firstDiff.OldValues : null,
                NewValues    = firstDiff != default ? firstDiff.NewValues : null,
                IpAddress    = context.Connection.RemoteIpAddress?.ToString(),
                UserAgent    = context.Request.Headers.UserAgent.ToString()[..Math.Min(500,
                               context.Request.Headers.UserAgent.ToString().Length)]
            });
            await db.SaveChangesAsync();
        }
        catch
        {
            // Audit failure should never break the request
        }
    }
}
