using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;
using System.Text;
using AspNetCoreRateLimit;
using Rfx.Api.Data;
using Rfx.Api.Configuration;
using Rfx.Api.Middleware;
using Rfx.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// ── SERILOG ──────────────────────────────────────────────────────────────────
Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.ApplicationInsights(
        builder.Configuration["ApplicationInsights:ConnectionString"] ?? "InstrumentationKey=00000000-0000-0000-0000-000000000000",
        TelemetryConverter.Traces)
    .CreateLogger();

builder.Host.UseSerilog();

// ── CONFIGURATION ─────────────────────────────────────────────────────────────
var jwtSettings = builder.Configuration.GetSection("Jwt").Get<JwtSettings>()
    ?? throw new InvalidOperationException(
        "Configuration section 'Jwt' is required. Add Jwt:Secret, Jwt:Issuer, Jwt:Audience.");

// HMAC-SHA256 requires a signing key of at least 256 bits (32 bytes)
if (string.IsNullOrEmpty(jwtSettings.Secret) || jwtSettings.Secret.Length < 32)
    throw new InvalidOperationException(
        "Jwt:Secret must be at least 32 characters for HMAC-SHA256. " +
        $"Current length: {jwtSettings.Secret?.Length ?? 0}.");
var appSettings = builder.Configuration.GetSection("App").Get<AppSettings>()
    ?? throw new InvalidOperationException(
        "Configuration section 'App' is required. Add App:BaseUrl, App:FrontendUrl, etc.");

// ── DATABASE (EF CORE 10 + SQL SERVER 2025) ───────────────────────────────────
var dbConnStr = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException(
        "ConnectionStrings:DefaultConnection is required. " +
        "Set it in appsettings.json or environment variable ConnectionStrings__DefaultConnection.");

builder.Services.AddDbContext<RfxDbContext>(options =>
    options.UseSqlServer(
        dbConnStr,
        sql => {
            sql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(10), errorNumbersToAdd: null);
            sql.CommandTimeout(30);
            sql.UseAzureSqlDefaults(); // SQL Server 2025 / Azure SQL optimisations
        })
    .EnableSensitiveDataLogging(builder.Environment.IsDevelopment())
    .EnableDetailedErrors(builder.Environment.IsDevelopment())
);

// ── REDIS CACHE ───────────────────────────────────────────────────────────────
builder.Services.AddStackExchangeRedisCache(options => {
    options.Configuration = builder.Configuration.GetConnectionString("Redis");
    options.InstanceName  = "rfx:";
});

// ── JWT AUTHENTICATION ────────────────────────────────────────────────────────
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options => {
        options.TokenValidationParameters = new TokenValidationParameters {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey         = new SymmetricSecurityKey(
                                         Encoding.UTF8.GetBytes(jwtSettings.Secret)),
            ValidateIssuer           = true,
            ValidIssuer              = jwtSettings.Issuer,
            ValidateAudience         = true,
            ValidAudience            = jwtSettings.Audience,
            ValidateLifetime         = true,
            ClockSkew                = TimeSpan.Zero
        };
        options.Events = new JwtBearerEvents {
            OnMessageReceived = ctx => {
                // Allow token from cookie for browser clients
                var token = ctx.Request.Cookies["access_token"];
                if (!string.IsNullOrEmpty(token))
                    ctx.Token = token;
                return Task.CompletedTask;
            },
            OnTokenValidated = async ctx => {
                // Validate TokenVersion against the database record.
                // This ensures tokens issued before a password change are rejected.
                // Runs on every authenticated request — use scoped DbContext via DI.
                var db = ctx.HttpContext.RequestServices
                    .GetRequiredService<RfxDbContext>();

                var userIdStr  = ctx.Principal?.FindFirst(
                    System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                var versionStr = ctx.Principal?.FindFirst("tokenVersion")?.Value;

                if (!Guid.TryParse(userIdStr, out var userId) ||
                    !int.TryParse(versionStr, out var claimedVersion))
                {
                    ctx.Fail("Invalid token claims.");
                    return;
                }

                // This runs before TenantContextMiddleware, so core.Users' RLS filter
                // predicate has no SESSION_CONTEXT('TenantId') to match against yet —
                // set it here from the token's own (already cryptographically
                // validated) claims so the lookup below can actually see the row.
                var tenantIdStr   = ctx.Principal?.FindFirst("tenantId")?.Value;
                var supplierIdStr = ctx.Principal?.FindFirst("supplierId")?.Value;
                var roleStr       = ctx.Principal?.FindFirst(
                    System.Security.Claims.ClaimTypes.Role)?.Value;

                await db.Database.ExecuteSqlRawAsync(
                    "EXEC core.SetSessionContext @TenantId, @UserId, @UserRole, @SupplierId",
                    new Microsoft.Data.SqlClient.SqlParameter("@TenantId",
                        string.IsNullOrEmpty(tenantIdStr) ? DBNull.Value : Guid.Parse(tenantIdStr)),
                    new Microsoft.Data.SqlClient.SqlParameter("@UserId", userId),
                    new Microsoft.Data.SqlClient.SqlParameter("@UserRole", roleStr ?? "free_account"),
                    new Microsoft.Data.SqlClient.SqlParameter("@SupplierId",
                        string.IsNullOrEmpty(supplierIdStr) ? DBNull.Value : Guid.Parse(supplierIdStr)));

                // Check cached or DB token version to avoid a DB hit per request.
                // Using DB here is correct for security-critical validation.
                var user = await db.Users
                    .AsNoTracking()
                    .Select(u => new { u.Id, u.TokenVersion, u.IsActive })
                    .FirstOrDefaultAsync(u => u.Id == userId);

                if (user is null || !user.IsActive)
                {
                    ctx.Fail("User not found or inactive.");
                    return;
                }

                if (user.TokenVersion != claimedVersion)
                {
                    ctx.Fail("Token has been invalidated (password changed or logged out).");
                }
            }
        };
    });

builder.Services.AddAuthorization(options => {
    options.AddPolicy("TenantAdminOnly",  p => p.RequireRole("tenant_admin", "rfx_admin"));
    options.AddPolicy("BuyerOnly",        p => p.RequireRole("tenant_admin", "buyer_user", "evaluator", "rfx_admin"));
    options.AddPolicy("SupplierOnly",     p => p.RequireRole("supplier", "free_account", "rfx_admin"));
    options.AddPolicy("EvaluatorOnly",    p => p.RequireRole("evaluator", "tenant_admin", "rfx_admin"));
    options.AddPolicy("AdminOnly",        p => p.RequireRole("rfx_admin"));
    options.AddPolicy("Authenticated",    p => p.RequireAuthenticatedUser());
});

// ── RATE LIMITING ─────────────────────────────────────────────────────────────
builder.Services.AddMemoryCache();
builder.Services.Configure<IpRateLimitOptions>(options => {
    options.EnableEndpointRateLimiting = true;
    options.StackBlockedRequests       = false;
    options.GeneralRules = [
        new() { Endpoint = "*",              Period = "1s",   Limit = 10  },
        new() { Endpoint = "*",              Period = "1m",   Limit = 200 },
        new() { Endpoint = "*:/api/auth/*",  Period = "15m",  Limit = 5   }
    ];
});
builder.Services.AddInMemoryRateLimiting();
builder.Services.AddSingleton<IRateLimitConfiguration, RateLimitConfiguration>();

// ── CORS ──────────────────────────────────────────────────────────────────────
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
    options.AddPolicy("RfxPolicy", policy =>
        policy.WithOrigins(allowedOrigins)
              .AllowAnyMethod()
              .AllowAnyHeader()
              .AllowCredentials()
    )
);

// ── APPLICATION SERVICES ──────────────────────────────────────────────────────
builder.Services.AddSingleton<JwtSettings>(_ => jwtSettings);
builder.Services.AddSingleton<AppSettings>(_ => appSettings);

// Core
builder.Services.AddScoped<IAuthService,           AuthService>();
builder.Services.AddScoped<ITenantService,         TenantService>();
builder.Services.AddScoped<IUserService,           UserService>();

// RFX
builder.Services.AddScoped<IRfxService,            RfxService>();
builder.Services.AddScoped<IBidService,            BidService>();
builder.Services.AddScoped<IQaService,             QaService>();
builder.Services.AddScoped<IEvaluationService,     EvaluationService>();
builder.Services.AddScoped<IAwardService,          AwardService>();

// Supplier
builder.Services.AddScoped<ISupplierService,       SupplierService>();
builder.Services.AddScoped<IMarketplaceService,    MarketplaceService>();
builder.Services.AddScoped<IMatchingService,       MatchingService>();
builder.Services.AddScoped<ISubscriptionService,   SubscriptionService>();
// Document
builder.Services.AddScoped<IDocumentService,       DocumentService>();

// Analytics
builder.Services.AddScoped<IAnalyticsService,      AnalyticsService>();

// Infrastructure
builder.Services.AddScoped<INotificationService,   NotificationService>();
builder.Services.AddScoped<IAiService,             AiService>();
builder.Services.AddScoped<IWebhookService,        WebhookService>();
builder.Services.AddScoped<IEmailService,          EmailService>();
builder.Services.AddScoped<IDocuSignService,       DocuSignService>();
builder.Services.AddScoped<IBlobStorageService,    BlobStorageService>();
builder.Services.AddScoped<IStripeService,         StripeService>();

// Session context (SQL Server RLS)
builder.Services.AddScoped<ISessionContextService, SessionContextService>();

// HTTP client factory (used by WebhookService for outbound delivery)
builder.Services.AddHttpClient();

// Note: AutoMapper and FluentValidation are available as packages
// Add mapping profiles and validators as the team builds features

// ── HTTP + SWAGGER ────────────────────────────────────────────────────────────
builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.PropertyNamingPolicy =
        System.Text.Json.JsonNamingPolicy.CamelCase);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c => {
    c.SwaggerDoc("v1", new OpenApiInfo {
        Title   = "Rfx API",
        Version = "v1",
        Description = "Enterprise Procurement Intelligence Platform"
    });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme {
        Type         = SecuritySchemeType.Http,
        Scheme       = "bearer",
        BearerFormat = "JWT"
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement {{
        new OpenApiSecurityScheme {
            Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
        }, []
    }});
});

builder.Services.AddApplicationInsightsTelemetry();
var sqlConnStr   = dbConnStr; // Already validated above
var redisConnStr  = builder.Configuration.GetConnectionString("Redis")
                      ?? "localhost:6379"; // fallback for local dev without Redis

builder.Services.AddHealthChecks()
    .AddSqlServer(sqlConnStr,   name: "sqlserver", tags: ["db"])
    .AddRedis(redisConnStr,     name: "redis",     tags: ["cache"]);

// ── BUILD APP ─────────────────────────────────────────────────────────────────
var app = builder.Build();

if (app.Environment.IsDevelopment()) {
    app.UseSwagger();
    app.UseSwaggerUI(c => c.SwaggerEndpoint("/swagger/v1/swagger.json", "Rfx v1"));
}

// Global exception handler — MUST be first to catch exceptions from all middleware
app.UseExceptionHandler(errorApp => errorApp.Run(async context => {
    var ex = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
    context.Response.ContentType = "application/json";

    if (ex is RfxValidationException ve)
    {
        context.Response.StatusCode = 400;
        await context.Response.WriteAsJsonAsync(new { success = false, error = ve.Message });
    }
    else if (ex is InvalidOperationException ioe)
    {
        // Distinguish business logic errors from infrastructure errors.
        // EF Core and framework exceptions often start with specific known prefixes.
        // Business errors (from services) have short, user-friendly messages.
        var isInfraError = ioe.Message.Contains("Cannot use") ||
                           ioe.Message.Contains("connection") ||
                           ioe.Message.Contains("ObjectDisposed") ||
                           ioe.Message.Contains("DbContext") ||
                           ioe.Message.StartsWith("The instance of entity type") ||
                           ioe.Source?.StartsWith("Microsoft.EntityFrameworkCore") == true;

        if (isInfraError)
        {
            var logger2 = context.RequestServices.GetRequiredService<ILogger<Program>>();
            logger2.LogError(ex, "Infrastructure error for {Method} {Path}",
                context.Request.Method, context.Request.Path);
            context.Response.StatusCode = 500;
            await context.Response.WriteAsJsonAsync(new {
                success = false,
                error = "An unexpected error occurred. Please try again.",
                requestId = context.Items["RequestId"]?.ToString()
            });
        }
        else
        {
            context.Response.StatusCode = 400;
            await context.Response.WriteAsJsonAsync(new { success = false, error = ioe.Message });
        }
    }
    else if (ex is UnauthorizedAccessException)
    {
        context.Response.StatusCode = 403;
        await context.Response.WriteAsJsonAsync(new { success = false, error = "Access denied." });
    }
    else
    {
        // Unexpected error — log and return generic message (never expose stack trace)
        var logger = context.RequestServices
            .GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "Unhandled exception for {Method} {Path}",
            context.Request.Method, context.Request.Path);
        context.Response.StatusCode = 500;
        await context.Response.WriteAsJsonAsync(new {
            success = false,
            error = "An unexpected error occurred. Please try again or contact support.",
            requestId = context.Items["RequestId"]?.ToString()
        });
    }
}));

app.UseIpRateLimiting();
app.UseSerilogRequestLogging();
app.UseHttpsRedirection();
app.UseCors("RfxPolicy");
app.UseMiddleware<RequestIdMiddleware>();       // Assigns X-Request-Id before auth

// Hold one physical DB connection open for the whole request. SQL Server resets
// SESSION_CONTEXT via sp_reset_connection whenever a pooled connection is
// reacquired, so anything that sets it (OnTokenValidated below, TenantContextMiddleware)
// would have that silently undone the next time EF opens a fresh connection for a
// later query — and every RLS policy keyed on SESSION_CONTEXT would then see none
// of it. This must wrap authentication too, since OnTokenValidated itself queries
// core.Users (RLS-protected) before TenantContextMiddleware ever runs.
app.Use(async (context, next) => {
    var db = context.RequestServices.GetRequiredService<RfxDbContext>();
    await db.Database.OpenConnectionAsync();
    try
    {
        await next(context);
    }
    finally
    {
        await db.Database.CloseConnectionAsync();
    }
});

app.UseAuthentication();                        // MUST run before TenantContextMiddleware
app.UseAuthorization();                         // MUST run before TenantContextMiddleware
app.UseMiddleware<TenantContextMiddleware>();   // Sets SQL Server SESSION_CONTEXT (reads User.Identity)
app.UseMiddleware<AuditMiddleware>();           // Writes audit log after auth + session context set

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();
