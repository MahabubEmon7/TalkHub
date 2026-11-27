using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TalkHub.Application.Interfaces;
using TalkHub.Domain.Exceptions;

namespace TalkHub.Infrastructure.RealtimeKit;

public sealed class CloudflareRealtimeKitService : IRealtimeKitService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _httpClient;
    private readonly CloudflareRealtimeKitOptions _options;
    private readonly ILogger<CloudflareRealtimeKitService> _logger;

    public CloudflareRealtimeKitService(
        HttpClient httpClient,
        IOptions<CloudflareRealtimeKitOptions> options,
        ILogger<CloudflareRealtimeKitService> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<RealtimeKitMeetingResult> CreateMeetingAsync(string title, CancellationToken cancellationToken = default)
    {
        EnsureConfigured();

        var url = $"{_options.BaseUrl.TrimEnd('/')}/accounts/{_options.AccountId}/realtime/kit/{_options.AppId}/meetings";
        var data = await PostRealtimeKitAsync<CreateMeetingData>(
            url,
            new { title },
            "CreateMeeting",
            "REALTIMEKIT_MEETING_FAILED",
            "Failed to initialize voice meeting",
            d => !string.IsNullOrWhiteSpace(d.Id),
            cancellationToken);

        return new RealtimeKitMeetingResult(data.Id!);
    }

    public async Task<RealtimeKitParticipantTokenResult> AddParticipantAsync(
        string meetingId,
        string customParticipantId,
        string name,
        bool isHost,
        CancellationToken cancellationToken = default)
    {
        EnsureConfigured();

        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddMinutes(Math.Clamp(_options.TokenExpirationMinutes, 5, 1440));
        var presetName = isHost ? _options.HostPresetName : _options.ParticipantPresetName;

        var url = $"{_options.BaseUrl.TrimEnd('/')}/accounts/{_options.AccountId}/realtime/kit/{_options.AppId}/meetings/{meetingId}/participants";
        var body = new
        {
            custom_participant_id = customParticipantId,
            preset_name = presetName,
            name,
            token = new
            {
                expires_on = expiresAt.ToString("O")
            }
        };

        var data = await PostRealtimeKitAsync<AddParticipantData>(
            url,
            body,
            "AddParticipant",
            "REALTIMEKIT_TOKEN_FAILED",
            "Failed to issue voice token",
            d => !string.IsNullOrWhiteSpace(d.Id) && !string.IsNullOrWhiteSpace(d.ResolvedToken),
            cancellationToken);

        return new RealtimeKitParticipantTokenResult(data.Id!, data.ResolvedToken!, expiresAt);
    }

    private async Task<T> PostRealtimeKitAsync<T>(
        string url,
        object body,
        string operationName,
        string errorCode,
        string errorMessagePrefix,
        Func<T, bool> isValidData,
        CancellationToken cancellationToken) where T : class
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(body, options: JsonOptions)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiToken);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var rawBody = await response.Content.ReadAsStringAsync(cancellationToken);

        CloudflareEnvelope<T>? payload = null;
        if (!string.IsNullOrWhiteSpace(rawBody))
        {
            try
            {
                payload = JsonSerializer.Deserialize<CloudflareEnvelope<T>>(rawBody, JsonOptions);
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "Cloudflare RealtimeKit {Operation} returned non-JSON payload ({Status}).", operationName, (int)response.StatusCode);
            }
        }

        // RealtimeKit v4 endpoints wrap responses in "data", while other Cloudflare v4 endpoints use "result".
        var data = payload?.Data ?? payload?.Result;
        if (!response.IsSuccessStatusCode || payload?.Success != true || data is null || !isValidData(data))
        {
            var err = payload?.Errors?.FirstOrDefault()?.Message
                ?? payload?.Error?.Message
                ?? payload?.Message
                ?? response.ReasonPhrase
                ?? "Unknown error";
            _logger.LogError("Cloudflare RealtimeKit {Operation} failed ({Status}): {Error}", operationName, (int)response.StatusCode, err);
            throw new DomainException(errorCode, $"{errorMessagePrefix}: {err}");
        }

        return data;
    }

    private void EnsureConfigured()
    {
        if (string.IsNullOrWhiteSpace(_options.AccountId) ||
            string.IsNullOrWhiteSpace(_options.AppId) ||
            string.IsNullOrWhiteSpace(_options.ApiToken))
        {
            throw new DomainException(
                "REALTIMEKIT_NOT_CONFIGURED",
                "Cloudflare RealtimeKit credentials (AccountId, AppId, ApiToken) are not configured on the server.");
        }
    }

    private sealed class CloudflareEnvelope<T>
    {
        public bool Success { get; set; }
        public T? Data { get; set; }
        public T? Result { get; set; }
        public List<CloudflareError>? Errors { get; set; }
        public CloudflareError? Error { get; set; }
        public string? Message { get; set; }
    }

    private sealed class CloudflareError
    {
        public string? Message { get; set; }
    }

    private sealed class CreateMeetingData
    {
        public string? Id { get; set; }
    }

    private sealed class AddParticipantData
    {
        public string? Id { get; set; }

        [JsonPropertyName("token")]
        public string? Token { get; set; }

        [JsonPropertyName("authToken")]
        public string? AuthToken { get; set; }

        [JsonPropertyName("auth_token")]
        public string? AuthTokenSnake { get; set; }

        [JsonIgnore]
        public string? ResolvedToken => AuthToken ?? AuthTokenSnake ?? Token;
    }
}
