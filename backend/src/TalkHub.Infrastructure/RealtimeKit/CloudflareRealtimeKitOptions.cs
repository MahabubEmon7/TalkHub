namespace TalkHub.Infrastructure.RealtimeKit;

public sealed class CloudflareRealtimeKitOptions
{
    public const string SectionName = "RealtimeKit";

    public string BaseUrl { get; set; } = "https://api.cloudflare.com/client/v4";
    public string AccountId { get; set; } = string.Empty;
    public string AppId { get; set; } = string.Empty;
    public string ApiToken { get; set; } = string.Empty;
    public string HostPresetName { get; set; } = "group_call_host";
    public string ParticipantPresetName { get; set; } = "group_call_participant";
    public int TokenExpirationMinutes { get; set; } = 60;
}
