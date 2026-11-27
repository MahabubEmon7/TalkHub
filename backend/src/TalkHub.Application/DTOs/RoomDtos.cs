using System.ComponentModel.DataAnnotations;
using TalkHub.Domain.Enums;

namespace TalkHub.Application.DTOs;

public sealed record CreateRoomRequest(
    [Required, StringLength(80, MinimumLength = 2)]
    string Name,
    [StringLength(500)]
    string? Description,
    [Range(2, 50)]
    int MaxParticipants,
    RoomType RoomType,
    [StringLength(64, MinimumLength = 4)]
    string? Password,
    [Range(15, 720)]
    int DurationMinutes = 180);

public sealed record JoinRoomRequest(
    string? Password = null);

public sealed record ParticipantResponse(
    string GuestId,
    string Nickname,
    bool IsMuted,
    string ConnectionStatus,
    DateTimeOffset JoinedAt,
    bool IsHost);

public sealed record RoomSummaryResponse(
    string RoomCode,
    string Name,
    string Description,
    int ActiveParticipants,
    int MaxParticipants,
    string RoomType,
    string Status,
    bool HasPassword,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt);

public sealed record RoomDetailResponse(
    string RoomCode,
    string Name,
    string Description,
    string CreatedByGuestId,
    int ActiveParticipants,
    int MaxParticipants,
    string RoomType,
    string Status,
    bool HasPassword,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    IReadOnlyList<ParticipantResponse> Participants);

public sealed record RealtimeKitTokenResponse(
    string RoomCode,
    string MeetingId,
    string ParticipantId,
    string AuthToken,
    DateTimeOffset ExpiresAt);
