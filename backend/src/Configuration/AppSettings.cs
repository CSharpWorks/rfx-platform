namespace Rfx.Api.Configuration;

public class JwtSettings
{
    public string Secret   { get; set; } = null!;
    public string Issuer   { get; set; } = null!;
    public string Audience { get; set; } = null!;
}

public class AppSettings
{
    public string  BaseUrl              { get; set; } = null!;
    public string  FrontendUrl          { get; set; } = null!;
    public string  SendGridFromEmail    { get; set; } = null!;
    public string  SendGridFromName     { get; set; } = null!;
    public string  BlobContainerName    { get; set; } = "rfx-documents";
    public string  ServiceBusTopicName  { get; set; } = "rfx-events";
    public string  StripeWebhookSecret  { get; set; } = null!;
    public string  AnthropicModel       { get; set; } = "claude-sonnet-4-6";
}
