using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Rfx.Api.Entities;

public interface IHasTimestamps
{
    DateTime CreatedAt { get; set; }
    DateTime UpdatedAt { get; set; }
}

// ─── TENANT ──────────────────────────────────────────────────────────────────
public class Tenant : IHasTimestamps
{
    public Guid     Id                    { get; set; } = Guid.NewGuid();
    public string   Name                  { get; set; } = null!;
    public string   Slug                  { get; set; } = null!;
    public string?  LogoUrl               { get; set; }
    public string   PrimaryColor          { get; set; } = "#2066B2";
    public bool     SsoConfigured         { get; set; }
    public string?  SsoProvider           { get; set; }
    public string?  SsoMetadataUrl        { get; set; }
    public bool     BrandingComplete      { get; set; }
    public bool     TeamConfigured        { get; set; }
    public bool     TemplatesActivated    { get; set; }
    public bool     FirstRfxReady         { get; set; }
    public byte     SetupCompletionPct    { get; set; }
    public string?  Config                { get; set; } // JSON
    public bool     IsActive              { get; set; } = true;
    public DateTime CreatedAt             { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt             { get; set; } = DateTime.UtcNow;

    // Navigation
    public ICollection<User>     Users     { get; set; } = [];
    public ICollection<RfxEvent> RfxEvents { get; set; } = [];
}

// ─── USER ─────────────────────────────────────────────────────────────────────
public class User : IHasTimestamps
{
    public Guid     Id                      { get; set; } = Guid.NewGuid();
    public string   Email                   { get; set; } = null!;
    public string?  PasswordHash            { get; set; }
    public string?  FullName                { get; set; }
    public string?  Phone                   { get; set; }
    public string   Role                    { get; set; } = null!;
    public Guid?    TenantId               { get; set; }
    public Guid?    SupplierId             { get; set; }
    public bool     IsActive                { get; set; } = true;
    public bool     EmailVerified           { get; set; }
    public string?  EmailVerificationToken  { get; set; }
    public string?  PasswordResetToken      { get; set; }
    public DateTime? PasswordResetExpiry    { get; set; }
    public int      TokenVersion            { get; set; }
    public byte     FailedLoginAttempts     { get; set; }
    public DateTime? LockoutUntil           { get; set; }
    public DateTime? LastLoginAt            { get; set; }
    public string?  RefreshTokenHash        { get; set; }
    public DateTime? RefreshTokenExpiry     { get; set; }
    public bool     DoNotSell              { get; set; }
    public DateTime? TermsAcceptedAt        { get; set; }
    public DateTime CreatedAt               { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt               { get; set; } = DateTime.UtcNow;

    // Navigation
    public Tenant?          Tenant   { get; set; }
    public SupplierProfile? Supplier { get; set; }
}

// ─── NAICS CODE ───────────────────────────────────────────────────────────────
public class NaicsCode
{
    [Key]
    public string Code          { get; set; } = null!;
    public string Title         { get; set; } = null!;
    public string Sector        { get; set; } = null!;
    public string SubsectorCode { get; set; } = null!;
}

// ─── SERVICE REGION ───────────────────────────────────────────────────────────
public class ServiceRegion
{
    [Key]
    public string  Code           { get; set; } = null!;
    public string  DisplayName    { get; set; } = null!;
    public string  RegionType     { get; set; } = null!;
    public string? AdjacentCodes  { get; set; } // JSON array
}

// ─── SUPPLIER PROFILE ─────────────────────────────────────────────────────────
public class SupplierProfile : IHasTimestamps
{
    public Guid     Id                      { get; set; } = Guid.NewGuid();
    public string   CompanyName             { get; set; } = null!;
    public string?  Description             { get; set; }
    public string?  Website                 { get; set; }
    public short?   YearFounded             { get; set; }
    public string?  CompanySize             { get; set; }
    public string?  AnnualRevenueRange      { get; set; }
    public string   SubscriptionTier        { get; set; } = "free_account";
    public string?  SubscriptionRegions     { get; set; } // JSON
    public byte     ProfileCompletenessPct  { get; set; }
    public string   VerifiedBadgeStatus     { get; set; } = "NOT_APPLIED";
    public DateTime? VerifiedBadgeGrantedAt { get; set; }
    public DateTime? VerifiedBadgeExpiresAt { get; set; }
    public string?  StripeCustomerId        { get; set; }
    public bool     Nmsdc                   { get; set; }
    public DateOnly? NmsdcCertExpiry        { get; set; }
    public bool     IsActive                { get; set; } = true;
    public bool     OnboardingComplete      { get; set; }
    public DateTime CreatedAt               { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt               { get; set; } = DateTime.UtcNow;

    // Navigation
    public ICollection<SupplierNaics>         NaicsCodes       { get; set; } = [];
    public ICollection<SupplierRegion>        Regions          { get; set; } = [];
    public ICollection<SupplierDocument>      Documents        { get; set; } = [];
    public ICollection<SupplierRfxMatch>      Matches          { get; set; } = [];
    public ICollection<Bid>                   Bids             { get; set; } = [];
    public ICollection<SupplierTeamMember>    TeamMembers      { get; set; } = [];
    public ICollection<SubscriptionPayment>   Payments         { get; set; } = [];
}

// ─── RFX EVENT ────────────────────────────────────────────────────────────────
public class RfxEvent : IHasTimestamps
{
    public Guid     Id                      { get; set; } = Guid.NewGuid();
    public Guid     TenantId               { get; set; }
    public Guid     CreatedByUserId        { get; set; }
    public string   ReferenceNumber        { get; set; } = null!;
    public string   Title                  { get; set; } = null!;
    public string   RfxType               { get; set; } = null!;
    public string   Status                 { get; set; } = "DRAFT";
    public string?  ScopeOfWork            { get; set; }
    public string?  EvalCriteria           { get; set; } // JSON
    public string?  RequiredDocuments      { get; set; } // JSON
    public decimal? EstimatedValueMin      { get; set; }
    public decimal? EstimatedValueMax      { get; set; }
    public DateTime? SubmissionDeadline    { get; set; }
    public DateTime? QaCloseDeadline       { get; set; }
    public DateTime? EvaluationTargetDate  { get; set; }
    public bool     IsPublicBidBoard       { get; set; } = true;
    public Guid?    AwardedSupplierId      { get; set; }
    public string?  AwardRationale         { get; set; }
    public string?  AwardDocumentStatus    { get; set; }
    public string?  DocuSignEnvelopeId     { get; set; }
    public string?  NotificationSentFlags  { get; set; } // JSON
    public bool     AiDraftGenerated       { get; set; }
    public Guid?    AiPromptVersionId      { get; set; }
    public DateTime? PublishedAt           { get; set; }
    public DateTime? AwardedAt             { get; set; }
    public DateTime? CancelledAt           { get; set; }
    public string?  CancellationReason     { get; set; }
    public bool     IsDeleted              { get; set; } // Soft delete for query filter
    public DateTime CreatedAt              { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt              { get; set; } = DateTime.UtcNow;

    // Navigation
    public Tenant                       Tenant         { get; set; } = null!;
    public User                         CreatedBy      { get; set; } = null!;
    public SupplierProfile?             AwardedSupplier{ get; set; }
    public ICollection<RfxNaics>        NaicsCodes     { get; set; } = [];
    public ICollection<RfxRegion>       Regions        { get; set; } = [];
    public ICollection<Bid>             Bids           { get; set; } = [];
    public ICollection<Invitation>      Invitations    { get; set; } = [];
    public ICollection<RfxEvaluator>    Evaluators     { get; set; } = [];
    public ICollection<QaQuestion>      Questions      { get; set; } = [];
    public ICollection<RfxStatusHistory> StatusHistory { get; set; } = [];
}

// ─── BID ──────────────────────────────────────────────────────────────────────
public class Bid : IHasTimestamps
{
    public Guid     Id                      { get; set; } = Guid.NewGuid();
    public Guid     RfxId                  { get; set; }
    public Guid     SupplierId             { get; set; }
    public Guid     TenantId              { get; set; }
    public string   Status                 { get; set; } = "DRAFT";
    public string?  ResponseData           { get; set; } // JSON
    public decimal? BidStrengthScore       { get; set; }
    public string?  BidStrengthBreakdown   { get; set; } // JSON
    public byte?    WinProbabilityMin      { get; set; }
    public byte?    WinProbabilityMax      { get; set; }
    public string?  WinProbabilityConfidence { get; set; }
    public string?  AiEvalBrief            { get; set; }
    public string?  AiDebrief              { get; set; }
    public string?  WithdrawalReason       { get; set; }
    public DateTime? SubmittedAt           { get; set; }
    public DateTime? WithdrawnAt           { get; set; }
    public bool     IsDeleted              { get; set; }
    public DateTime CreatedAt              { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt              { get; set; } = DateTime.UtcNow;

    // Navigation
    public RfxEvent          RfxEvent         { get; set; } = null!;
    public SupplierProfile   Supplier         { get; set; } = null!;
    public ICollection<BidDocument>      Documents       { get; set; } = [];
    public ICollection<EvaluationScore>  EvaluationScores{ get; set; } = [];
}

// ─── SUPPORTING ENTITIES ──────────────────────────────────────────────────────
public class SupplierNaics
{
    public Guid   SupplierId { get; set; }
    public string NaicsCode  { get; set; } = null!;
    public bool   IsPrimary  { get; set; }
    public SupplierProfile Supplier  { get; set; } = null!;
    public NaicsCode       Naics    { get; set; } = null!;
}

public class SupplierRegion
{
    public Guid   SupplierId { get; set; }
    public string RegionCode { get; set; } = null!;
    public SupplierProfile Supplier { get; set; } = null!;
    public ServiceRegion   Region   { get; set; } = null!;
}

public class SupplierDocument  // Note: uses UploadedAt instead of CreatedAt (SQL schema)
{
    public Guid     Id              { get; set; } = Guid.NewGuid();
    public Guid     SupplierId     { get; set; }
    public string   DocType        { get; set; } = null!;
    public string   DisplayName    { get; set; } = null!;
    public string   BlobStorageKey { get; set; } = null!;
    public int?     FileSizeBytes  { get; set; }
    public string?  MimeType       { get; set; }
    public string   ScanStatus     { get; set; } = "PENDING";
    public DateTime? ScanCompletedAt { get; set; }
    public DateOnly? ExpiresAt     { get; set; }
    public bool     IsActive       { get; set; } = true;
    public DateTime UploadedAt     { get; set; } = DateTime.UtcNow;
    // UploadedAt is the creation timestamp for documents (no separate CreatedAt in SQL)
    public SupplierProfile Supplier { get; set; } = null!;
}

public class SupplierTenantContext : IHasTimestamps
{
    public Guid    SupplierId      { get; set; }
    public Guid    TenantId       { get; set; }
    public bool    IsPreferred     { get; set; }
    public bool    IsBlocked       { get; set; }
    public string? BuyerNotes      { get; set; }
    public decimal? PerformanceScore { get; set; }
    public int     TotalBids       { get; set; }
    public int     TotalAwards     { get; set; }
    public DateTime CreatedAt      { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt      { get; set; } = DateTime.UtcNow;
}

public class SupplierTeamMember
{
    public Guid   SupplierId { get; set; }
    public Guid   UserId     { get; set; }
    public string TeamRole   { get; set; } = "CONTRIBUTOR";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class SubscriptionPayment
{
    public Guid     Id                    { get; set; } = Guid.NewGuid();
    public Guid     SupplierId           { get; set; }
    public string   PlanTier             { get; set; } = null!;
    public string?  PlanRegions          { get; set; } // JSON
    public long     AmountCents          { get; set; }  // BIGINT in SQL
    public string   BillingCycle         { get; set; } = null!;
    public DateTime BillingPeriodStart   { get; set; }
    public DateTime BillingPeriodEnd     { get; set; }
    public DateTime? PaidAt             { get; set; }
    public string   PaymentStatus        { get; set; } = "PENDING";
    public string?  StripePaymentIntentId { get; set; }
    public DateTime CreatedAt            { get; set; } = DateTime.UtcNow;
    public SupplierProfile Supplier { get; set; } = null!;
}

public class SupplierRfxMatch
{
    public Guid   Id                  { get; set; } = Guid.NewGuid();
    public Guid   RfxId              { get; set; }
    public Guid   SupplierId         { get; set; }
    public byte   MatchScore          { get; set; }
    public string MatchLevel          { get; set; } = null!;
    public byte   NaicsExactScore     { get; set; }
    public byte   NaicsAdjacentScore  { get; set; }
    public byte   RegionExactScore    { get; set; }
    public byte   RegionAdjacentScore { get; set; }
    public byte   SizeScore           { get; set; }
    public bool   AlertSent           { get; set; }
    public DateTime? AlertSentAt      { get; set; }
    public DateTime ComputedAt        { get; set; } = DateTime.UtcNow;
    public RfxEvent        RfxEvent  { get; set; } = null!;
    public SupplierProfile Supplier   { get; set; } = null!;
}

public class Watchlist
{
    public Guid     SupplierId { get; set; }
    public Guid     RfxId     { get; set; }
    public DateTime SavedAt   { get; set; } = DateTime.UtcNow;
}

public class RfxNaics
{
    public Guid   RfxId     { get; set; }
    public string NaicsCode { get; set; } = null!;
}

public class RfxRegion
{
    public Guid   RfxId      { get; set; }
    public string RegionCode { get; set; } = null!;
}

public class RfxStatusHistory
{
    public Guid    Id          { get; set; } = Guid.NewGuid();
    public Guid    RfxId      { get; set; }
    public string? FromStatus  { get; set; }
    public string  ToStatus    { get; set; } = null!;
    public Guid?   ActorId    { get; set; }
    public string? Reason      { get; set; }
    public DateTime CreatedAt  { get; set; } = DateTime.UtcNow;
}

public class RfxEvaluator
{
    public Guid     RfxId           { get; set; }
    public Guid     EvaluatorUserId { get; set; }
    public DateTime AssignedAt      { get; set; } = DateTime.UtcNow;
    public bool     HasSubmitted    { get; set; }
    public DateTime? SubmittedAt    { get; set; }
    public User     Evaluator       { get; set; } = null!;
}

public class Invitation
{
    public Guid     Id         { get; set; } = Guid.NewGuid();
    public Guid     RfxId     { get; set; }
    public Guid     SupplierId { get; set; }
    public Guid     TenantId  { get; set; }
    public string   Status     { get; set; } = "INVITED";
    public DateTime InvitedAt  { get; set; } = DateTime.UtcNow;
}

public class BidDocument
{
    public Guid    Id             { get; set; } = Guid.NewGuid();
    public Guid    BidId         { get; set; }
    public Guid?   SupplierDocId { get; set; }
    public string  DisplayName   { get; set; } = null!;
    public string? BlobStorageKey{ get; set; }
    public DateTime AttachedAt   { get; set; } = DateTime.UtcNow;
    public Bid Bid { get; set; } = null!;
}

public class EvaluationScore
{
    public Guid    Id              { get; set; } = Guid.NewGuid();
    public Guid    RfxId         { get; set; }
    public Guid    BidId         { get; set; }
    public Guid    EvaluatorUserId{ get; set; }
    public Guid    TenantId      { get; set; }
    public string  CriterionName  { get; set; } = null!;
    public byte    CriterionWeight{ get; set; }
    public decimal Score          { get; set; }
    public string? Notes          { get; set; }
    public bool    IsFinal        { get; set; }
    public DateTime ScoredAt      { get; set; } = DateTime.UtcNow;
    public Bid Bid { get; set; } = null!;
}

public class QaQuestion
{
    public Guid    Id                  { get; set; } = Guid.NewGuid();
    public Guid    RfxId             { get; set; }
    public Guid    SupplierId         { get; set; }
    public Guid    TenantId          { get; set; }
    public string  QuestionText        { get; set; } = null!;
    public string  Status              { get; set; } = "PENDING";
    public string? TopicClassification { get; set; }
    public int     SequenceNumber      { get; set; }
    public DateTime CreatedAt          { get; set; } = DateTime.UtcNow;
    public QaAnswer? Answer            { get; set; }
}

public class QaAnswer
{
    public Guid     Id               { get; set; } = Guid.NewGuid();
    public Guid     QuestionId      { get; set; }
    public Guid     RfxId          { get; set; }
    public Guid     TenantId       { get; set; }
    public string   AnswerText      { get; set; } = null!;
    public Guid     AnsweredByUserId{ get; set; }
    public bool     ModifiesScope   { get; set; }
    public DateTime PublishedAt     { get; set; } = DateTime.UtcNow;
    public QaQuestion Question { get; set; } = null!;
}

public class Notification
{
    public Guid    Id               { get; set; } = Guid.NewGuid();
    public Guid    UserId          { get; set; }
    public Guid?   SupplierId      { get; set; }
    public Guid?   TenantId        { get; set; }
    public Guid?   RfxId           { get; set; }
    public string  NotificationType { get; set; } = null!;
    public string  Title            { get; set; } = null!;
    public string  Message          { get; set; } = null!;
    public string? ActionUrl        { get; set; }
    public bool    IsRead           { get; set; }
    public DateTime? ReadAt         { get; set; }
    public bool    EmailSent        { get; set; }
    public DateTime? EmailSentAt    { get; set; }
    public DateTime CreatedAt       { get; set; } = DateTime.UtcNow;
    public User User { get; set; } = null!;
}

public class NotificationPreference
{
    public Guid   Id               { get; set; } = Guid.NewGuid();
    public Guid   UserId          { get; set; }
    public string NotificationType { get; set; } = null!;
    public bool   InApp            { get; set; } = true;
    public bool   Email            { get; set; } = true;
    public TimeOnly? QuietHoursStart { get; set; }
    public TimeOnly? QuietHoursEnd   { get; set; }
    public User User { get; set; } = null!;
}

public class MonthlyRollup
{
    public Guid    Id           { get; set; } = Guid.NewGuid();
    public string  EntityType   { get; set; } = null!;
    public Guid    EntityId    { get; set; }
    public string  MeasureKey   { get; set; } = null!;
    public decimal? MeasureValue{ get; set; }
    public DateOnly PeriodMonth  { get; set; }
    public DateTime ComputedAt   { get; set; } = DateTime.UtcNow;
}

public class Webhook
{
    public Guid    Id            { get; set; } = Guid.NewGuid();
    public Guid    TenantId     { get; set; }
    public string  Url           { get; set; } = null!;
    public string  EventTypes    { get; set; } = null!; // JSON
    public string  SecretKeyName { get; set; } = null!;
    public bool    IsActive      { get; set; } = true;
    public DateTime CreatedAt    { get; set; } = DateTime.UtcNow;
}

public class WebhookDelivery
{
    public Guid    Id             { get; set; } = Guid.NewGuid();
    public Guid    WebhookId     { get; set; }
    public Guid    TenantId      { get; set; }
    public string  EventType      { get; set; } = null!;
    public string  Payload        { get; set; } = null!;
    public short?  ResponseStatus { get; set; }
    public string? ResponseBody   { get; set; }
    public bool    Success        { get; set; }
    public byte    AttemptCount   { get; set; } = 1;
    public DateTime? NextRetryAt  { get; set; }
    public DateTime DeliveredAt   { get; set; } = DateTime.UtcNow;
}

public class AiPromptVersion
{
    public Guid    Id         { get; set; } = Guid.NewGuid();
    public string  PromptName { get; set; } = null!;
    public string  Version    { get; set; } = null!;
    public string  PromptText { get; set; } = null!;
    public string  Model      { get; set; } = "claude-sonnet-4-6";
    public bool    IsActive   { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class AuditLog
{
    public Guid    Id           { get; set; } = Guid.NewGuid();
    public Guid?   ActorId     { get; set; }
    public string  Action       { get; set; } = null!;
    public string  ResourceType { get; set; } = null!;
    public string? ResourceId   { get; set; }
    public string? OldValues    { get; set; } // JSON
    public string? NewValues    { get; set; } // JSON
    public string? IpAddress    { get; set; }
    public string? UserAgent    { get; set; }
    public Guid?   TenantId    { get; set; }
    public DateTime CreatedAt   { get; set; } = DateTime.UtcNow;
}
