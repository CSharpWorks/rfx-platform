using Microsoft.EntityFrameworkCore;
using Serilog;
using Rfx.Api.Data;
using Rfx.Api.Services;
using Rfx.Api.Configuration;

// =============================================================================
// RFX WORKER SERVICES — .NET 10 Bootstrap
// Background workers: ProactiveAlert, DeadlineReminder, AnalyticsRollup,
//   StaleMatchRefresh, ServiceBus consumer, Maintenance
// Shares service interfaces and DbContext from Rfx.Api project via
// ProjectReference in Rfx.Workers.csproj
// =============================================================================

var builder = Host.CreateApplicationBuilder(args);

// ── SERILOG ───────────────────────────────────────────────────────────────────
Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .CreateLogger();

builder.Logging.ClearProviders();
builder.Logging.AddSerilog();

// ── EF CORE 10 + SQL SERVER 2025 ─────────────────────────────────────────────
builder.Services.AddDbContext<RfxDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection is required in workers config."),
        sql => {
            sql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(10), null);
            sql.CommandTimeout(60);
            sql.UseAzureSqlDefaults();
        })
);

// ── REDIS (StackExchange.Redis) ───────────────────────────────────────────────
builder.Services.AddStackExchangeRedisCache(options => {
    options.Configuration = builder.Configuration.GetConnectionString("Redis");
    options.InstanceName  = "rfx:";
});

// ── SHARED SERVICE REGISTRATIONS ──────────────────────────────────────────────
// Services defined in Rfx.Api, shared via ProjectReference
builder.Services.AddSingleton(
    builder.Configuration.GetSection("App").Get<AppSettings>() ?? new AppSettings());
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<IMatchingService,     MatchingService>();
builder.Services.AddScoped<IAnalyticsService,    AnalyticsService>();
builder.Services.AddScoped<IAiService,           AiService>();
builder.Services.AddScoped<IDocuSignService,     DocuSignService>();
builder.Services.AddScoped<IEmailService,        EmailService>();
builder.Services.AddScoped<IBlobStorageService,  BlobStorageService>();
builder.Services.AddScoped<ISupplierService,     SupplierService>();
builder.Services.AddScoped<IWebhookService,      WebhookService>();
builder.Services.AddScoped<ISessionContextService, SessionContextService>();

// ── HOSTED WORKER SERVICES (.NET BackgroundService) ───────────────────────────
builder.Services.AddHostedService<ProactiveAlertWorker>();
builder.Services.AddHostedService<DeadlineReminderWorker>();
builder.Services.AddHostedService<AnalyticsRollupWorker>();
builder.Services.AddHostedService<StaleMatchRefreshWorker>();
builder.Services.AddHostedService<ServiceBusWorker>();
builder.Services.AddHostedService<MaintenanceWorker>();

// ── INFRASTRUCTURE ────────────────────────────────────────────────────────────
builder.Services.AddHttpClient();
builder.Services.AddApplicationInsightsTelemetryWorkerService(
    builder.Configuration["ApplicationInsights:ConnectionString"]);

var host = builder.Build();
await host.RunAsync();
