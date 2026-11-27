using TalkHub.Domain.Enums;

namespace TalkHub.Domain.Entities;

public sealed class RoomParticipant
{
    public Guid Id { get; private set; }
    public Guid RoomId { get; private set; }
    public Room Room { get; private set; } = null!;
    public Guid GuestUserId { get; private set; }
    public GuestUser GuestUser { get; private set; } = null!;
    public string? RealtimeKitParticipantId { get; private set; }
    public DateTimeOffset JoinedAt { get; private set; }
    public DateTimeOffset? LeftAt { get; private set; }
    public bool IsMuted { get; private set; }
    public ParticipantConnectionStatus ConnectionStatus { get; private set; }

    private RoomParticipant() { }

    public RoomParticipant(Guid roomId, Guid guestUserId, DateTimeOffset joinedAt)
    {
        Id = Guid.NewGuid();
        RoomId = roomId;
        GuestUserId = guestUserId;
        JoinedAt = joinedAt;
        IsMuted = false;
        ConnectionStatus = ParticipantConnectionStatus.Connecting;
    }

    public void AttachRealtimeKitParticipantId(string participantId)
    {
        if (!string.IsNullOrWhiteSpace(participantId))
        {
            RealtimeKitParticipantId = participantId.Trim();
        }
    }

    public void MarkConnected() => ConnectionStatus = ParticipantConnectionStatus.Connected;

    public void MarkReconnecting() => ConnectionStatus = ParticipantConnectionStatus.Reconnecting;

    public void SetMuted(bool isMuted) => IsMuted = isMuted;

    public void Leave(DateTimeOffset leftAt)
    {
        if (LeftAt is not null)
        {
            return;
        }

        LeftAt = leftAt;
        ConnectionStatus = ParticipantConnectionStatus.Disconnected;
    }
}
