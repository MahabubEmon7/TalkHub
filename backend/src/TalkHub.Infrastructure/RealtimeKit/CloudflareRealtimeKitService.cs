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
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(new { title }, options: JsonOptions)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiToken);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var payload = await response.Content.ReadFromJsonAsync<CloudflareEnvelope<CreateMeetingData>>(JsonOptions, cancellationToken);

        if (!response.IsSuccessStatusCode || payload?.Success != true || string.IsNullOrWhiteSpace(payload.Result?.Id))
        {
            var err = payload?.Errors?.FirstOrDefault()?.Message ?? response.ReasonPhrase ?? "Unknown error";
            _logger.LogError("Cloudflare RealtimeKit CreateMeeting failed ({Status}): {Error}", (int)response.StatusCode, err);
            throw new DomainException("REALTIMEKIT_MEETING_FAILED", $"Failed to initialize voice meeting: {err}");
        }

        return new RealtimeKitMeetingResult(payload.Result.Id);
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
                not_before = now.ToString("O"),
                expires_on = expiresAt.ToString("O")
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(body, options: JsonOptions)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiToken);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var payload = await response.Content.ReadFromJsonAsync<CloudflareEnvelope<AddParticipantData>>(JsonOptions, cancellationToken);

        var authToken = payload?.Result?.AuthToken;
        var participantId = payload?.Result?.Id;

        if (!response.IsSuccessStatusCode || payload?.Success != true || string.IsNullOrWhiteSpace(authToken) || string.IsNullOrWhiteSpace(participantId))
        {
            var err = payload?.Errors?.FirstOrDefault()?.Message ?? response.ReasonPhrase ?? "Unknown error";
            _logger.LogError("Cloudflare RealtimeKit AddParticipant failed ({Status}): {Error}", (int)response.StatusCode, err);
            throw new DomainException("REALTIMEKIT_TOKEN_FAILED", $"Failed to issue voice token: {err}");
        }

        return new RealtimeKitParticipantTokenResult(participantId, authToken, expiresAt);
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
        public T? Result { get; set; }
        public List<CloudflareError>? Errors { get; set; }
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

        [JsonPropertyName("authToken")]
        public string? AuthToken { get; set; }
    }
}
