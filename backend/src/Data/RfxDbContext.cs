using Microsoft.EntityFrameworkCore;
using Rfx.Api.Entities;

namespace Rfx.Api.Data;

public class RfxDbContext(DbContextOptions<RfxDbContext> options)
    : DbContext(options)
{
    // ── CORE ──────────────────────────────────────────────────────────────────
    public DbSet<Tenant>                    Tenants                   { get; set; }
    public DbSet<User>                      Users                     { get; set; }
    public DbSet<NaicsCode>                 NaicsCodes                { get; set; }
    public DbSet<ServiceRegion>             ServiceRegions            { get; set; }
    public DbSet<Notification>              Notifications             { get; set; }
    public DbSet<NotificationPreference>    NotificationPreferences   { get; set; }
    public DbSet<Webhook>                   Webhooks                  { get; set; }
    public DbSet<WebhookDelivery>           WebhookDeliveries         { get; set; }
    public DbSet<AiPromptVersion>           AiPromptVersions          { get; set; }

    // ── SUPPLIER ──────────────────────────────────────────────────────────────
    public DbSet<SupplierProfile>           SupplierProfiles          { get; set; }
    public DbSet<SupplierNaics>             SupplierNaics             { get; set; }
    public DbSet<SupplierRegion>            SupplierRegions           { get; set; }
    public DbSet<SupplierDocument>          SupplierDocuments         { get; set; }
    public DbSet<SubscriptionPayment>       SubscriptionPayments      { get; set; }
    public DbSet<SupplierTenantContext>     SupplierTenantContexts    { get; set; }
    public DbSet<SupplierTeamMember>        SupplierTeamMembers       { get; set; }
    public DbSet<SupplierRfxMatch>          SupplierRfxMatches        { get; set; }
    public DbSet<Watchlist>                 Watchlists                { get; set; }

    // ── RFX ───────────────────────────────────────────────────────────────────
    public DbSet<RfxEvent>                  RfxEvents                 { get; set; }
    public DbSet<RfxNaics>                  RfxNaics                  { get; set; }
    public DbSet<RfxRegion>                 RfxRegions                { get; set; }
    public DbSet<RfxStatusHistory>          RfxStatusHistories        { get; set; }
    public DbSet<RfxEvaluator>              RfxEvaluators             { get; set; }
    public DbSet<Invitation>                Invitations               { get; set; }
    public DbSet<Bid>                       Bids                      { get; set; }
    public DbSet<BidDocument>              BidDocuments               { get; set; }
    public DbSet<EvaluationScore>           EvaluationScores          { get; set; }
    public DbSet<QaQuestion>               QaQuestions                { get; set; }
    public DbSet<QaAnswer>                 QaAnswers                  { get; set; }

    // ── ANALYTICS ─────────────────────────────────────────────────────────────
    public DbSet<MonthlyRollup>             MonthlyRollups            { get; set; }

    // ── AUDIT ─────────────────────────────────────────────────────────────────
    public DbSet<AuditLog>                  AuditLogs                 { get; set; }

    protected override void OnModelCreating(ModelBuilder mb)
    {
        base.OnModelCreating(mb);

        // ── SCHEMA MAPPINGS ───────────────────────────────────────────────────
        mb.Entity<Tenant>()                  .ToTable("Tenants",               "core");
        mb.Entity<User>()                    .ToTable("Users",                 "core");
        mb.Entity<NaicsCode>()               .ToTable("NaicsCodes",            "core");
        mb.Entity<ServiceRegion>()           .ToTable("ServiceRegions",        "core");
        mb.Entity<Notification>()            .ToTable("Notifications",         "core");
        mb.Entity<NotificationPreference>()  .ToTable("NotificationPreferences","core");
        mb.Entity<Webhook>()                 .ToTable("Webhooks",              "core");
        mb.Entity<WebhookDelivery>()         .ToTable("WebhookDeliveries",     "core");
        mb.Entity<AiPromptVersion>()         .ToTable("AiPromptVersions",      "core");
        mb.Entity<AuditLog>()                .ToTable("AuditLog",              "audit");

        mb.Entity<SupplierProfile>()         .ToTable("SupplierProfiles",      "supplier");
        mb.Entity<SupplierNaics>()           .ToTable("SupplierNaics",         "supplier");
        mb.Entity<SupplierRegion>()          .ToTable("SupplierRegions",       "supplier");
        mb.Entity<SupplierDocument>()        .ToTable("SupplierDocuments",     "supplier");
        mb.Entity<SubscriptionPayment>()     .ToTable("SubscriptionPayments",  "supplier");
        mb.Entity<SupplierTenantContext>()   .ToTable("SupplierTenantContext", "supplier");
        mb.Entity<SupplierTeamMember>()      .ToTable("SupplierTeamMembers",   "supplier");
        mb.Entity<SupplierRfxMatch>()        .ToTable("SupplierRfxMatches",    "supplier");
        mb.Entity<Watchlist>()               .ToTable("Watchlist",             "supplier");

        mb.Entity<RfxEvent>()               .ToTable("RfxEvents",             "rfx");
        mb.Entity<RfxNaics>()               .ToTable("RfxNaics",              "rfx");
        mb.Entity<RfxRegion>()              .ToTable("RfxRegions",            "rfx");
        mb.Entity<RfxStatusHistory>()       .ToTable("RfxStatusHistory",      "rfx");
        mb.Entity<RfxEvaluator>()           .ToTable("RfxEvaluators",         "rfx");
        mb.Entity<Invitation>()             .ToTable("Invitations",           "rfx");
        mb.Entity<Bid>()                    .ToTable("Bids",                  "rfx");
        mb.Entity<BidDocument>()            .ToTable("BidDocuments",          "rfx");
        mb.Entity<EvaluationScore>()        .ToTable("EvaluationScores",      "rfx");
        mb.Entity<QaQuestion>()             .ToTable("QaQuestions",           "rfx");
        mb.Entity<QaAnswer>()               .ToTable("QaAnswers",             "rfx");

        mb.Entity<MonthlyRollup>()          .ToTable("MonthlyRollup",         "analytics");

        // ── COMPOSITE KEYS ────────────────────────────────────────────────────
        mb.Entity<SupplierNaics>()
            .HasKey(e => new { e.SupplierId, e.NaicsCode });
        mb.Entity<SupplierNaics>()
            .HasOne(sn => sn.Supplier)
            .WithMany(s => s.NaicsCodes)
            .HasForeignKey(sn => sn.SupplierId)
            .OnDelete(DeleteBehavior.Cascade);  // Matches SQL: ON DELETE CASCADE
        mb.Entity<SupplierRegion>()
            .HasKey(e => new { e.SupplierId, e.RegionCode });
        mb.Entity<SupplierTenantContext>()
            .HasKey(e => new { e.SupplierId, e.TenantId });
        mb.Entity<SupplierTeamMember>()
            .HasKey(e => new { e.SupplierId, e.UserId });
        mb.Entity<RfxNaics>()
            .HasKey(e => new { e.RfxId, e.NaicsCode });
        mb.Entity<RfxRegion>()
            .HasKey(e => new { e.RfxId, e.RegionCode });
        mb.Entity<RfxEvaluator>()
            .HasKey(e => new { e.RfxId, e.EvaluatorUserId });
        mb.Entity<Watchlist>()
            .HasKey(e => new { e.SupplierId, e.RfxId });

        // RfxEvaluator.Evaluator navigation doesn't match RfxEvaluator.EvaluatorUserId
        // by convention ("Evaluator" + "Id" != "EvaluatorUserId") — same shadow-FK
        // class of bug as RfxEvent.CreatedBy above.
        mb.Entity<RfxEvaluator>()
            .HasOne(e => e.Evaluator)
            .WithMany()
            .HasForeignKey(e => e.EvaluatorUserId)
            .OnDelete(DeleteBehavior.Restrict); // Matches SQL: FK_RfxEval_User (no cascade)

        // SupplierRfxMatch.RfxEvent navigation doesn't match SupplierRfxMatch.RfxId by
        // convention ("RfxEvent" + "Id" != "RfxId"), and RfxEvent has no inverse
        // "Matches" collection either — same shadow-FK bug class as above.
        mb.Entity<SupplierRfxMatch>()
            .HasOne(m => m.RfxEvent)
            .WithMany()
            .HasForeignKey(m => m.RfxId)
            .OnDelete(DeleteBehavior.Restrict); // Matches SQL: FK_Match_Rfx (no cascade)
        mb.Entity<SupplierRfxMatch>()
            .HasOne(m => m.Supplier)
            .WithMany(s => s.Matches)
            .HasForeignKey(m => m.SupplierId)
            .OnDelete(DeleteBehavior.Restrict); // Matches SQL: FK_Match_Supplier (no cascade)

        // ── RFXEVENT: explicit FKs for dependents with no inverse navigation ───
        // RfxNaics/RfxRegion/RfxEvaluator/Invitation/QaQuestion/RfxStatusHistory all
        // have an RfxId column but no "RfxEvent" navigation property back, so
        // convention can't match it to RfxId and would instead invent a shadow
        // "RfxEventId" column that doesn't exist in the real SQL schema.
        mb.Entity<RfxEvent>()
            .HasMany(r => r.NaicsCodes)
            .WithOne()
            .HasForeignKey(n => n.RfxId)
            .OnDelete(DeleteBehavior.Cascade); // Matches SQL: FK_RfxNaics_Rfx ON DELETE CASCADE
        mb.Entity<RfxEvent>()
            .HasMany(r => r.Regions)
            .WithOne()
            .HasForeignKey(rr => rr.RfxId)
            .OnDelete(DeleteBehavior.Cascade); // Matches SQL: FK_RfxRegions_Rfx ON DELETE CASCADE
        mb.Entity<RfxEvent>()
            .HasMany(r => r.Evaluators)
            .WithOne()
            .HasForeignKey(e => e.RfxId)
            .OnDelete(DeleteBehavior.Restrict); // Matches SQL: FK_RfxEval_Rfx (no cascade)
        mb.Entity<RfxEvent>()
            .HasMany(r => r.Invitations)
            .WithOne()
            .HasForeignKey(i => i.RfxId)
            .OnDelete(DeleteBehavior.Restrict); // Matches SQL: FK_Inv_Rfx (no cascade)
        mb.Entity<RfxEvent>()
            .HasMany(r => r.Questions)
            .WithOne()
            .HasForeignKey(q => q.RfxId)
            .OnDelete(DeleteBehavior.Restrict); // QaQuestions has no ON DELETE CASCADE in SQL
        mb.Entity<RfxEvent>()
            .HasMany(r => r.StatusHistory)
            .WithOne()
            .HasForeignKey(h => h.RfxId)
            .OnDelete(DeleteBehavior.Restrict); // Matches SQL: FK_RfxHist_Rfx (no cascade)

        // ── JSON COLUMNS (SQL Server 2025 native JSON support) ────────────────
        mb.Entity<RfxEvent>()
            .Property(e => e.EvalCriteria)
            .HasColumnType("nvarchar(max)");
        mb.Entity<RfxEvent>()
            .Property(e => e.RequiredDocuments)
            .HasColumnType("nvarchar(max)");
        mb.Entity<Bid>()
            .Property(e => e.ResponseData)
            .HasColumnType("nvarchar(max)");
        mb.Entity<Bid>()
            .Property(e => e.BidStrengthBreakdown)
            .HasColumnType("nvarchar(max)");

        // ── RELATIONSHIPS ─────────────────────────────────────────────────────
        mb.Entity<User>()
            .HasOne(u => u.Tenant)
            .WithMany(t => t.Users)
            .HasForeignKey(u => u.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        mb.Entity<RfxEvent>()
            .HasOne(r => r.Tenant)
            .WithMany(t => t.RfxEvents)
            .HasForeignKey(r => r.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        // RfxEvent.CreatedBy navigation doesn't match RfxEvent.CreatedByUserId by
        // convention ("CreatedBy" + "Id" != "CreatedByUserId"), so without this EF
        // invents a shadow "CreatedById" column that doesn't exist in the real schema.
        mb.Entity<RfxEvent>()
            .HasOne(r => r.CreatedBy)
            .WithMany()
            .HasForeignKey(r => r.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict); // Matches SQL: FK_Rfx_CreatedBy (no cascade)

        mb.Entity<Bid>()
            .HasOne(b => b.RfxEvent)
            .WithMany(r => r.Bids)
            .HasForeignKey(b => b.RfxId)
            .OnDelete(DeleteBehavior.Restrict);

        mb.Entity<EvaluationScore>()
            .HasOne(e => e.Bid)
            .WithMany(b => b.EvaluationScores)
            .HasForeignKey(e => e.BidId)
            .OnDelete(DeleteBehavior.Restrict);

        mb.Entity<QaAnswer>()
            .HasOne(a => a.Question)
            .WithOne(q => q.Answer)
            .HasForeignKey<QaAnswer>(a => a.QuestionId)
            .OnDelete(DeleteBehavior.Cascade);

        // User → SupplierProfile (explicit FK to match SQL migration)
        mb.Entity<User>()
            .HasOne(u => u.Supplier)
            .WithMany()
            .HasForeignKey(u => u.SupplierId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);

        // Bid.TenantId → Tenants (explicit FK to match SQL migration)
        mb.Entity<Bid>()
            .HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(b => b.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        // ── QUERY FILTERS (additional safety layer on top of SQL RLS) ────────
        // Note: Primary enforcement is SQL Server RLS via session context.
        // These filters add application-layer protection as a second defense.
        mb.Entity<RfxEvent>()
            .HasQueryFilter(r => r.IsDeleted == false);
        mb.Entity<Bid>()
            .HasQueryFilter(b => b.IsDeleted == false);

        // ── INDEXES ───────────────────────────────────────────────────────────
        mb.Entity<User>()
            .HasIndex(u => u.Email).IsUnique();
        mb.Entity<Tenant>()
            .HasIndex(t => t.Slug).IsUnique();
        mb.Entity<SupplierRfxMatch>()
            .HasIndex(m => new { m.RfxId, m.SupplierId }).IsUnique();
        // NOTE: UQ_Bids_PerRfx is a FILTERED unique index in SQL migration
        // (WHERE IsDeleted = 0) — do NOT configure via EF Core HasIndex().IsUnique()
        // which would create a conflicting unfiltered index.
        // Uniqueness is enforced at the database layer only for active bids.
        mb.Entity<Bid>()
            .HasIndex(b => new { b.RfxId, b.SupplierId });  // Non-unique — filtering in SQL

        // ── AUDIT LOG: composite PK matching SQL migration ────────────────────
        // SQL: CONSTRAINT PK_AuditLog PRIMARY KEY CLUSTERED (Id, CreatedAt)
        mb.Entity<AuditLog>()
            .HasKey(e => new { e.Id, e.CreatedAt });

        // ── SUPPLIERPROFILE: explicit Regions relationship ────────────────────
        // Prevents name clash: SupplierProfile.Regions (ICollection<SupplierRegion>)
        // vs DbSet<ServiceRegion> ServiceRegions on this context.
        mb.Entity<SupplierProfile>()
            .HasMany(s => s.Regions)
            .WithOne(r => r.Supplier)
            .HasForeignKey(r => r.SupplierId)
            .OnDelete(DeleteBehavior.Cascade);

        // SupplierTeamMember/SubscriptionPayment have no inverse navigation back to
        // SupplierProfile, so convention would otherwise invent a shadow
        // "SupplierProfileId" FK instead of reusing the existing SupplierId column.
        // FK_STM_Supplier / FK_STM_User in SQL migration have no ON DELETE CASCADE
        // (default NO ACTION) — match that here, and note this also fixes insert
        // ordering: without a configured relationship EF doesn't know the User row
        // must be inserted before the team-member row referencing it.
        mb.Entity<SupplierProfile>()
            .HasMany(s => s.TeamMembers)
            .WithOne()
            .HasForeignKey(tm => tm.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        mb.Entity<SupplierTeamMember>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(tm => tm.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        mb.Entity<SupplierProfile>()
            .HasMany(s => s.Payments)
            .WithOne(p => p.Supplier)
            .HasForeignKey(p => p.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        // ── SUPPLIERDOCUMENT: no separate CreatedAt/UpdatedAt in SQL ─────────
        // SupplierDocument uses UploadedAt as its single timestamp.
        // No IHasTimestamps — no UpdatedAt to auto-set in SaveChangesAsync.
    }

    // ── AUDIT DIFF CAPTURE + AUTO-UPDATE UpdatedAt ──────────────────────────────
    // Last captured audit diffs — populated inside SaveChangesAsync BEFORE the save.
    // AuditMiddleware reads this AFTER 'await next(context)' to write audit log.
    // This is per-request safe because DbContext is scoped (one instance per request).
    public IReadOnlyList<(string EntityType, string EntityId, string? OldValues, string? NewValues)>
        LastAuditDiffs { get; private set; } =
            Array.Empty<(string, string, string?, string?)>();

    // Legacy method kept for backward compatibility — reads captured diffs
    public IReadOnlyList<(string EntityType, string EntityId, string? OldValues, string? NewValues)>
        CaptureAuditChanges() => LastAuditDiffs;

    public override async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        // ── Capture audit diffs BEFORE saving (ChangeTracker is still populated) ──
        var diffs = new List<(string, string, string?, string?)>();
        foreach (var entry in ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            // Skip AuditLog itself to prevent infinite recursion
            if (entry.Entity is AuditLog) continue;

            var entityType = entry.Entity.GetType().Name;
            var entityId   = entry.Properties
                .FirstOrDefault(p => p.Metadata.IsPrimaryKey())?.CurrentValue?.ToString() ?? "unknown";

            string? oldVals = entry.State == EntityState.Added ? null
                : System.Text.Json.JsonSerializer.Serialize(
                    entry.Properties.Where(p => p.IsModified)
                        .ToDictionary(p => p.Metadata.Name, p => p.OriginalValue));
            string? newVals = entry.State == EntityState.Deleted ? null
                : System.Text.Json.JsonSerializer.Serialize(
                    entry.Properties.Where(p => p.IsModified)
                        .ToDictionary(p => p.Metadata.Name, p => p.CurrentValue));

            diffs.Add((entityType, entityId, oldVals, newVals));
        }
        LastAuditDiffs = diffs;

        // ── Auto-update UpdatedAt on modified entities ─────────────────────────
        foreach (var entry in ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Modified))
        {
            if (entry.Entity is IHasTimestamps entity)
                entity.UpdatedAt = DateTime.UtcNow;
        }

        return await base.SaveChangesAsync(ct);
    }
}
