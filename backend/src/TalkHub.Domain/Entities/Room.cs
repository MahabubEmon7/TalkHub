using TalkHub.Domain.Enums;
using TalkHub.Domain.Exceptions;

namespace TalkHub.Domain.Entities;

public sealed class Room
{
    private readonly List<RoomParticipant> _participants = [];

    public Guid Id { get; private set; }
    public string RoomCode { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public Guid CreatedByGuestId { get; private set; }
    public GuestUser CreatedByGuest { get; private set; } = null!;
    public int MaxParticipants { get; private set; }
    public RoomType RoomType { get; private set; }
    public string? PasswordHash { get; private set; }
    public RoomStatus Status { get; private set; }
    public string? RealtimeKitMeetingId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }

    public IReadOnlyCollection<RoomParticipant> Participants => _participants.AsReadOnly();

    private Room() { }

    public Room(
        string roomCode,
        string name,
        string description,
        Guid createdByGuestId,
        int maxParticipants,
        RoomType roomType,
        string? passwordHash,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        if (string.IsNullOrWhiteSpace(roomCode))
        {
            throw new DomainException("INVALID_ROOM_CODE", "Room code cannot be empty.");
        }

        var trimmedName = name?.Trim() ?? string.Empty;
        if (trimmedName.Length is < 2 or > 80)
        {
            throw new DomainException("INVALID_ROOM_NAME", "Room name must be between 2 and 80 characters.");
        }

        if (maxParticipants is < 2 or > 50)
        {
            throw new DomainException("INVALID_CAPACITY", "Max participants must be between 2 and 50.");
        }

        if (expiresAt <= createdAt)
        {
            throw new DomainException("INVALID_EXPIRATION", "Room expiration must be in the future.");
        }

        Id = Guid.NewGuid();
        RoomCode = roomCode.Trim().ToUpperInvariant();
        Name = trimmedName;
        Description = (description ?? string.Empty).Trim();
        CreatedByGuestId = createdByGuestId;
        MaxParticipants = maxParticipants;
        RoomType = roomType;
        PasswordHash = passwordHash;
        Status = RoomStatus.Active;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public bool IsPasswordProtected() => !string.IsNullOrEmpty(PasswordHash);

    public void AttachRealtimeKitMeetingId(string meetingId)
    {
        if (string.IsNullOrWhiteSpace(meetingId))
        {
            throw new DomainException("INVALID_MEETING_ID", "RealtimeKit meeting ID cannot be empty.");
        }

        RealtimeKitMeetingId = meetingId.Trim();
    }

    public int ActiveParticipantCount() => _participants.Count(p => p.LeftAt is null);

    public void AddParticipant(RoomParticipant participant)
    {
        _participants.Add(participant);
    }

    public void EnsureCanJoin(DateTimeOffset now, Guid guestUserId)
    {
        if (Status == RoomStatus.Closed)
        {
            throw new DomainException("ROOM_CLOSED", "This room has been closed.");
        }

        if (Status == RoomStatus.Expired || now >= ExpiresAt)
        {
            Status = RoomStatus.Expired;
            throw new DomainException("ROOM_EXPIRED", "This room has expired.");
        }

        var alreadyActive = _participants.Any(p => p.GuestUserId == guestUserId && p.LeftAt is null);
        if (alreadyActive)
        {
            return;
        }

        if (Status == RoomStatus.Full || ActiveParticipantCount() >= MaxParticipants)
        {
            Status = RoomStatus.Full;
            throw new DomainException("ROOM_FULL", "This room has reached its maximum participant capacity.");
        }
    }

    public void ReevaluateCapacityStatus(DateTimeOffset now)
    {
        if (Status is RoomStatus.Closed or RoomStatus.Expired)
        {
            return;
        }

        if (now >= ExpiresAt)
        {
            Status = RoomStatus.Expired;
            return;
        }

        Status = ActiveParticipantCount() >= MaxParticipants
            ? RoomStatus.Full
            : RoomStatus.Active;
    }

    public void Close(Guid requestingGuestUserId, DateTimeOffset now)
    {
        if (CreatedByGuestId != requestingGuestUserId)
        {
            throw new DomainException("UNAUTHORIZED_ROOM_CLOSE", "Only the room creator can close this room.");
        }

        if (Status == RoomStatus.Closed)
        {
            return;
        }

        Status = RoomStatus.Closed;
        foreach (var participant in _participants.Where(p => p.LeftAt is null))
        {
            participant.Leave(now);
        }
    }

    public void Expire(DateTimeOffset now)
    {
        if (Status == RoomStatus.Closed)
        {
            return;
        }

        Status = RoomStatus.Expired;
        foreach (var participant in _participants.Where(p => p.LeftAt is null))
        {
            participant.Leave(now);
        }
    }
}
