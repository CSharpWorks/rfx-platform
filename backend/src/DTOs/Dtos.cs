namespace Rfx.Api.DTOs;

// ─── AUTH ─────────────────────────────────────────────────────────────────────
public record LoginRequest(string Email, string Password);

public record RegisterSupplierRequest(
    string Email, string Password, string FullName, string CompanyName);

public record RegisterTenantRequest(
    string Email, string Password, string FullName, string CompanyName);

public record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public record PasswordResetRequest(string Email);
public record ResetPasswordRequest(string Token, string NewPassword);

public class AuthResult
{
    public bool    Success      { get; private set; }
    public string? AccessToken  { get; private set; }
    public string? RefreshToken { get; private set; }
    public UserDto? User        { get; private set; }
    public string?  Error       { get; private set; }

    public static AuthResult Ok(string access, string refresh, UserDto user) =>
        new() { Success = true, AccessToken = access, RefreshToken = refresh, User = user };
    public static AuthResult Fail(string error) =>
        new() { Success = false, Error = error };
}

public class UserDto
{
    public Guid    Id               { get; set; }
    public string  Email            { get; set; } = null!;
    public string? FullName         { get; set; }
    public string  Role             { get; set; } = null!;
    public Guid?   TenantId         { get; set; }
    public Guid?   SupplierId       { get; set; }
    public string? TenantName       { get; set; }
    public string? CompanyName      { get; set; }
    public string? SubscriptionTier { get; set; }
}

// ─── RFX ──────────────────────────────────────────────────────────────────────
public class RfxListFilter
{
    public string? Status   { get; set; }
    public string? RfxType  { get; set; }
    public string? Search   { get; set; }
    public int     Page     { get; set; } = 1;
    public int     PageSize { get; set; } = 25;
}

public class RfxListResult
{
    public List<RfxSummaryDto> Items { get; set; } = [];
    public int                 Total { get; set; }
}

public class RfxSummaryDto
{
    public Guid         Id               { get; set; }
    public string       ReferenceNumber  { get; set; } = null!;
    public string       Title            { get; set; } = null!;
    public string       RfxType          { get; set; } = null!;
    public string       Status           { get; set; } = null!;
    public DateTime?    SubmissionDeadline { get; set; }
    public decimal?     EstimatedValueMin  { get; set; }
    public decimal?     EstimatedValueMax  { get; set; }
    public int          BidCount           { get; set; }
    public int          InvitedCount       { get; set; }
    public DateTime?    PublishedAt        { get; set; }
    public List<string> NaicsCodes         { get; set; } = [];
    public List<string> Regions            { get; set; } = [];
}

public class RfxDetailDto : RfxSummaryDto
{
    public string?             ScopeOfWork        { get; set; }
    public List<EvalCriterionDto>? EvalCriteria   { get; set; }
    public List<RequiredDocDto>?   RequiredDocuments { get; set; }
    public DateTime?           QaCloseDeadline    { get; set; }
    public DateTime?           EvaluationTargetDate { get; set; }
    public int                 EvaluatorCount     { get; set; }
    public DateTime?           AwardedAt          { get; set; }
    public Guid?               AwardedSupplierId  { get; set; }
    public string?             AwardedSupplierName { get; set; }
}

public record EvalCriterionDto(string Name, int Weight, string? Description);
public record RequiredDocDto(string Label, bool Required);

public class CreateRfxRequest
{
    public string       Title       { get; set; } = null!;
    public string       RfxType     { get; set; } = null!;
    public List<string> NaicsCodes  { get; set; } = [];
    public List<string> Regions     { get; set; } = [];
}

public class UpdateRfxRequest
{
    public string?                 Title             { get; set; }
    public string?                 ScopeOfWork       { get; set; }
    public List<EvalCriterionDto>? EvalCriteria      { get; set; }
    public List<RequiredDocDto>?   RequiredDocuments  { get; set; }
    public decimal?                EstimatedValueMin  { get; set; }
    public decimal?                EstimatedValueMax  { get; set; }
    public DateTime?               SubmissionDeadline { get; set; }
    public DateTime?               QaCloseDeadline   { get; set; }
    public List<string>?           NaicsCodes        { get; set; }
    public List<string>?           Regions           { get; set; }
}

public record CancelRfxRequest(string Reason);

// ─── BIDS ─────────────────────────────────────────────────────────────────────
public record CreateBidRequest(Guid RfxId);
public record WithdrawBidRequest(string Reason);

public class UpdateBidRequest
{
    public Dictionary<string, string>? ResponseSections { get; set; }
}

public class BidDto
{
    public Guid     Id                  { get; set; }
    public Guid     RfxId              { get; set; }
    public string   RfxTitle           { get; set; } = null!;
    public string   RfxReferenceNumber { get; set; } = null!;
    public DateTime? RfxSubmissionDeadline { get; set; }
    public string   Status             { get; set; } = null!;
    public decimal? BidStrengthScore   { get; set; }
    public BidStrengthBreakdownDto? Breakdown { get; set; }
    public int?     WinProbabilityMin  { get; set; }
    public int?     WinProbabilityMax  { get; set; }
    public string?  WinProbabilityConfidence { get; set; }
    public string?  AiEvalBrief        { get; set; }
    public string?  AiDebrief          { get; set; }
    public DateTime? SubmittedAt       { get; set; }
    public Dictionary<string, string>? ResponseSections { get; set; }
}

public class BidStrengthBreakdownDto
{
    public decimal Completeness { get; set; }
    public decimal Compliance   { get; set; }
    public decimal Quality      { get; set; }
    public decimal Differentiation { get; set; }
    public decimal Timeliness   { get; set; }
    public List<string> CoachingTips { get; set; } = [];
}

// ─── MARKETPLACE ──────────────────────────────────────────────────────────────
public class MarketplaceFilter
{
    public string? NaicsCode  { get; set; }
    public string? Region     { get; set; }
    public string? RfxType    { get; set; }
    public string? MatchLevel { get; set; }
    public string? Search     { get; set; }
    public string  SortBy     { get; set; } = "match";
    public int     Page       { get; set; } = 1;
    public int     PageSize   { get; set; } = 25;
}

public class OpportunityDto
{
    public Guid         Id                { get; set; }
    public string       Title             { get; set; } = null!;
    public string       ReferenceNumber   { get; set; } = null!;
    public string       RfxType           { get; set; } = null!;
    public string       Status            { get; set; } = null!;
    public string?      MatchLevel        { get; set; }
    public int?         MatchScore        { get; set; }
    public DateTime?    SubmissionDeadline{ get; set; }
    public List<string> NaicsCodes        { get; set; } = [];
    public List<string> ServiceRegions    { get; set; } = [];
    public bool         OnWatchlist       { get; set; }
    public bool         IsNew             { get; set; }
    public int          SubmittedBidCount { get; set; }
    // Redacted fields — null for free_account outside subscribed regions
    public decimal?     EstimatedValueMin { get; set; }
    public decimal?     EstimatedValueMax { get; set; }
    public string?      ScopeOfWork       { get; set; }
    public List<EvalCriterionDto>? EvalCriteria { get; set; }
    public bool         IsRedacted        { get; set; }
    public Guid?        ExistingBidId     { get; set; }
}

public class WatchlistItemDto
{
    public Guid         RfxId          { get; set; }
    public string       Title          { get; set; } = null!;
    public string       RfxType        { get; set; } = null!;
    public string?      MatchLevel     { get; set; }
    public DateTime?    Deadline       { get; set; }
    public List<string> NaicsCodes     { get; set; } = [];
    public List<string> Regions        { get; set; } = [];
    public DateTime     SavedAt        { get; set; }
}

// ─── SUPPLIER ─────────────────────────────────────────────────────────────────
public class SupplierProfileDto
{
    public Guid     Id                     { get; set; }
    public string   CompanyName            { get; set; } = null!;
    public string?  Description            { get; set; }
    public string?  Website                { get; set; }
    public short?   YearFounded            { get; set; }
    public string?  CompanySize            { get; set; }
    public string?  AnnualRevenueRange     { get; set; }
    public string   SubscriptionTier       { get; set; } = null!;
    public byte     ProfileCompletenessPct { get; set; }
    public string   VerifiedBadgeStatus    { get; set; } = null!;
    public bool     Nmsdc                  { get; set; }
    public List<string>          NaicsCodes    { get; set; } = [];
    public List<string>          Regions       { get; set; } = [];
    public List<SupplierDocDto>  Documents     { get; set; } = [];
}

public class SupplierDocDto
{
    public Guid    Id          { get; set; }
    public string  DocType     { get; set; } = null!;
    public string  DisplayName { get; set; } = null!;
    public string  ScanStatus  { get; set; } = null!;
    public DateOnly? ExpiresAt { get; set; }
    public DateTime UploadedAt { get; set; }
}

public class UpdateSupplierProfileRequest
{
    public string?  Description        { get; set; }
    public string?  Website            { get; set; }
    public short?   YearFounded        { get; set; }
    public string?  CompanySize        { get; set; }
    public string?  AnnualRevenueRange { get; set; }
    public List<string>? NaicsCodes    { get; set; }
    public List<string>? Regions       { get; set; }
}

public class PresignedUrlRequest
{
    public string DocType     { get; set; } = null!;
    public string FileName    { get; set; } = null!;
    public string ContentType { get; set; } = null!;
}

public class PresignedUrlResponse
{
    public string UploadUrl    { get; set; } = null!;
    public string BlobKey      { get; set; } = null!;
    public DateTime ExpiresAt  { get; set; }
}

// ─── SUPPLIER DIRECTORY (Buyer view) ─────────────────────────────────────────
public class SupplierDirectoryFilter
{
    public string? Search      { get; set; }
    public string? NaicsCode   { get; set; }
    public string? Region      { get; set; }
    public bool?   VerifiedOnly{ get; set; }
    public bool?   PreferredOnly{ get; set; }
    public int     Page        { get; set; } = 1;
    public int     PageSize    { get; set; } = 25;
}

public class SupplierDirectoryItemDto
{
    public Guid     Id                  { get; set; }
    public string   CompanyName         { get; set; } = null!;
    public string   VerifiedBadgeStatus { get; set; } = null!;
    public bool     IsPreferred         { get; set; }
    public bool     IsBlocked           { get; set; }
    public bool     Nmsdc               { get; set; }
    public string?  SubscriptionTier    { get; set; }
    public List<string> NaicsCodes      { get; set; } = [];
    public List<string> Regions         { get; set; } = [];
    public int      TotalBids           { get; set; }
    public int      TotalAwards         { get; set; }
    public decimal? WinRate             { get; set; }
    public decimal? AvgBidScore         { get; set; }
    public DateTime MemberSince         { get; set; }
}

// ─── Q&A ──────────────────────────────────────────────────────────────────────
public class QaQuestionDto
{
    public Guid     Id                  { get; set; }
    public string   QuestionText        { get; set; } = null!;
    public string   Status              { get; set; } = null!;
    public string?  TopicClassification { get; set; }
    public int      SequenceNumber      { get; set; }
    public DateTime CreatedAt           { get; set; }
    public QaAnswerDto? Answer          { get; set; }
    // Only visible to buyer
    public Guid?    SupplierId          { get; set; }
    public string?  SupplierName        { get; set; }
}

public class QaAnswerDto
{
    public Guid     Id            { get; set; }
    public string   AnswerText    { get; set; } = null!;
    public bool     ModifiesScope { get; set; }
    public DateTime PublishedAt   { get; set; }
}

public record CreateQaQuestionRequest(Guid RfxId, string QuestionText);
public record PublishQaAnswerRequest(string AnswerText, bool ModifiesScope);

// ─── EVALUATION ──────────────────────────────────────────────────────────────
public class EvaluationScoreRequest
{
    public string  CriterionName  { get; set; } = null!;
    public decimal Score          { get; set; }
    public string? Notes          { get; set; }
}

public class EvaluationProgressDto
{
    public Guid   BidId           { get; set; }
    public string SupplierName    { get; set; } = null!;
    public int    CriteriaScoredCount { get; set; }
    public int    CriteriaTotalCount  { get; set; }
    public bool   IsComplete          { get; set; }
    public decimal? MyTotalScore      { get; set; }
}

// ─── AWARD ───────────────────────────────────────────────────────────────────
public class AwardRequest
{
    public Guid   WinningSupplierId  { get; set; }
    public string AwardRationale     { get; set; } = null!;
    public string DeliveryMethod     { get; set; } = "DOCUSIGN";
}


// ─── EVALUATION RANKINGS ─────────────────────────────────────────────────────
public class BidRankingDto
{
    public Guid    BidId            { get; set; }
    public Guid    SupplierId       { get; set; }
    public string  SupplierName     { get; set; } = null!;
    public decimal WeightedScore    { get; set; }
    public int     Rank             { get; set; }
    public int     EvaluatorCount   { get; set; }
    public int     WinProbabilityMin { get; set; }
    public int     WinProbabilityMax { get; set; }
}

// ─── ANALYTICS ───────────────────────────────────────────────────────────────
public class AnalyticsSummaryDto
{
    public string          Period     { get; set; } = null!;
    public decimal         NorthStar  { get; set; }
    public string          NorthStarKey { get; set; } = null!;
    public List<MeasureDto> Measures  { get; set; } = [];
    public List<InsightDto> Insights  { get; set; } = [];
}

public class MeasureDto
{
    public string   Key         { get; set; } = null!;
    public string   Label       { get; set; } = null!;
    public decimal? Value       { get; set; }
    public string   StatusLabel { get; set; } = null!;
    public string   StatusLevel { get; set; } = null!; // ON_TARGET, WARNING, CRITICAL
}

public class InsightDto
{
    public string Title     { get; set; } = null!;
    public string Description{ get; set; } = null!;
    public string Severity  { get; set; } = null!; // ACTION, WARNING, COMPLIANCE
    public string? ActionUrl{ get; set; }
}

// ─── NOTIFICATIONS ────────────────────────────────────────────────────────────
public class NotificationDto
{
    public Guid     Id               { get; set; }
    public string   NotificationType { get; set; } = null!;
    public string   Title            { get; set; } = null!;
    public string   Message          { get; set; } = null!;
    public string?  ActionUrl        { get; set; }
    public bool     IsRead           { get; set; }
    public DateTime CreatedAt        { get; set; }
}

public class NotificationPreferenceDto
{
    public string NotificationType { get; set; } = null!;
    public bool   InApp            { get; set; }
    public bool   Email            { get; set; }
}

public class UpdateNotificationPreferencesRequest
{
    public List<NotificationPreferenceDto> Preferences  { get; set; } = [];
    public string? QuietHoursStart { get; set; }
    public string? QuietHoursEnd   { get; set; }
}

// ─── SUBSCRIPTION ─────────────────────────────────────────────────────────────
public class SubscriptionStatusDto
{
    public string   Tier             { get; set; } = null!;
    public string?  BillingCycle     { get; set; }
    public DateTime? RenewalDate     { get; set; }
    public List<string> Regions      { get; set; } = [];
}

public class CreateSubscriptionRequest
{
    public string       PlanTier         { get; set; } = null!;
    public List<string> Regions          { get; set; } = [];
    public string       PaymentMethodId  { get; set; } = null!;
    public string       BillingCycle     { get; set; } = "monthly";
}

// ─── WEBHOOKS ─────────────────────────────────────────────────────────────────
public class CreateWebhookRequest
{
    public string       Url        { get; set; } = null!;
    public List<string> EventTypes { get; set; } = [];
}

public class WebhookDto
{
    public Guid         Id         { get; set; }
    public string       Url        { get; set; } = null!;
    public List<string> EventTypes { get; set; } = [];
    public bool         IsActive   { get; set; }
    public DateTime     CreatedAt  { get; set; }
}

// ─── AI ───────────────────────────────────────────────────────────────────────
public class GenerateRfxDraftRequest
{
    public string       Title       { get; set; } = null!;
    public List<string> NaicsCodes  { get; set; } = [];
    public string       Description { get; set; } = null!;
}

public class RfxDraftDto
{
    public string                  ScopeOfWork      { get; set; } = null!;
    public List<EvalCriterionDto>  EvalCriteria     { get; set; } = [];
    public SuggestedTimelineDto    SuggestedTimeline{ get; set; } = null!;
}

public record SuggestedTimelineDto(int QaDays, int SubmissionDays, int EvaluationDays);

// ─── ADMIN ────────────────────────────────────────────────────────────────────
public class InviteUserRequest
{
    public string Email { get; set; } = null!;
    public string Role  { get; set; } = null!;
}

public class TenantSetupDto
{
    public Guid   Id                  { get; set; }
    public string Name                { get; set; } = null!;
    public byte   SetupCompletionPct  { get; set; }
    public bool   BrandingComplete    { get; set; }
    public bool   TeamConfigured      { get; set; }
    public bool   TemplatesActivated  { get; set; }
    public bool   SsoConfigured       { get; set; }
    public bool   FirstRfxReady       { get; set; }
}
