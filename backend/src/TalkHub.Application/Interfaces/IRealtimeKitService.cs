namespace TalkHub.Application.Interfaces;

public sealed record RealtimeKitMeetingResult(string MeetingId);

public sealed record RealtimeKitParticipantTokenResult(
    string ParticipantId,
    string AuthToken,
    DateTimeOffset ExpiresAt);

public interface IRealtimeKitService
{
    Task<RealtimeKitMeetingResult> CreateMeetingAsync(string title, CancellationToken cancellationToken = default);

    Task<RealtimeKitParticipantTokenResult> AddParticipantAsync(
        string meetingId,
        string customParticipantId,
        string name,
        bool isHost,
        CancellationToken cancellationToken = default);
}
