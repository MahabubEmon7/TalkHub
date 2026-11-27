using System.Security.Cryptography;
using TalkHub.Application.Common;
using TalkHub.Application.DTOs;
using TalkHub.Application.Interfaces;
using TalkHub.Domain.Entities;
using TalkHub.Domain.Enums;
using TalkHub.Domain.Exceptions;

namespace TalkHub.Application.Services;

public interface IRoomService
{
    Task<RoomDetailResponse> CreateRoomAsync(GuestSessionContext guest, CreateRoomRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RoomSummaryResponse>> GetPublicRoomsAsync(string? search, bool excludeFull, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RoomSummaryResponse>> GetAllRoomsForAdminAsync(string? search, CancellationToken cancellationToken = default);
    Task<RoomSummaryResponse> GetRandomAvailableRoomAsync(CancellationToken cancellationToken = default);
    Task<RoomDetailResponse> GetRoomAsync(string roomCode, CancellationToken cancellationToken = default);
    Task<RoomDetailResponse> JoinRoomAsync(string roomCode, GuestSessionContext guest, JoinRoomRequest request, CancellationToken cancellationToken = default);
    Task LeaveRoomAsync(string roomCode, GuestSessionContext guest, CancellationToken cancellationToken = default);
    Task CloseRoomAsync(string roomCode, GuestSessionContext guest, CancellationToken cancellationToken = default);
    Task DeleteRoomAsAdminAsync(string roomCode, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ParticipantResponse>> GetParticipantsAsync(string roomCode, CancellationToken cancellationToken = default);
    Task<RealtimeKitTokenResponse> IssueRealtimeKitTokenAsync(string roomCode, GuestSessionContext guest, CancellationToken cancellationToken = default);
    Task UpdateMuteStateAsync(string roomCode, GuestSessionContext guest, bool isMuted, CancellationToken cancellationToken = default);
    Task HostSetParticipantMuteAsync(string roomCode, GuestSessionContext hostGuest, string targetGuestId, bool isMuted, CancellationToken cancellationToken = default);
}

public sealed class RoomService : IRoomService
{
    private const string RoomCodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private readonly IRoomRepository _roomRepository;
    private readonly IGuestUserRepository _guestUserRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IRealtimeKitService _realtimeKitService;
    private readonly IRoomBroadcaster _broadcaster;
    private readonly IUnitOfWork _unitOfWork;

    public RoomService(
        IRoomRepository roomRepository,
        IGuestUserRepository guestUserRepository,
        IPasswordHasher passwordHasher,
        IRealtimeKitService realtimeKitService,
        IRoomBroadcaster broadcaster,
        IUnitOfWork unitOfWork)
    {
        _roomRepository = roomRepository;
        _guestUserRepository = guestUserRepository;
        _passwordHasher = passwordHasher;
        _realtimeKitService = realtimeKitService;
        _broadcaster = broadcaster;
        _unitOfWork = unitOfWork;
    }

    public async Task<RoomDetailResponse> CreateRoomAsync(
        GuestSessionContext guest,
        CreateRoomRequest request,
        CancellationToken cancellationToken = default)
    {
        var guestUser = await _guestUserRepository.GetByIdAsync(guest.GuestUserId, cancellationToken)
            ?? throw new DomainException("GUEST_NOT_FOUND", "Guest session not found.");

        var now = DateTimeOffset.UtcNow;
        await EnsureNotInAnotherActiveRoomAsync(guestUser.Id, allowedRoomId: null, now, cancellationToken);
        guestUser.Touch(now);

        var roomCode = await GenerateUniqueRoomCodeAsync(cancellationToken);
        var passwordHash = !string.IsNullOrWhiteSpace(request.Password)
            ? _passwordHasher.Hash(request.Password)
            : null;

        var room = new Room(
            roomCode,
            request.Name,
            request.Description ?? string.Empty,
            guestUser.Id,
            request.MaxParticipants,
            request.RoomType,
            passwordHash,
            now,
            now.AddMinutes(request.DurationMinutes));

        var creatorParticipant = new RoomParticipant(room.Id, guestUser.Id, now);
        room.AddParticipant(creatorParticipant);
        room.ReevaluateCapacityStatus(now);

        await _roomRepository.AddAsync(room, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var created = await _roomRepository.GetByCodeAsync(room.RoomCode, includeParticipants: true, cancellationToken)
            ?? throw new DomainException("ROOM_NOT_FOUND", "Created room could not be loaded.");

        if (created.RoomType == RoomType.Public)
        {
            await _broadcaster.RoomCreatedAsync(MapSummary(created), cancellationToken);
        }

        return MapDetail(created);
    }

    public async Task<IReadOnlyList<RoomSummaryResponse>> GetPublicRoomsAsync(
        string? search,
        bool excludeFull,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var rooms = await _roomRepository.GetPublicActiveRoomsAsync(search, excludeFull, now, cancellationToken);
        return rooms.Select(MapSummary).ToList();
    }

    public async Task<RoomSummaryResponse> GetRandomAvailableRoomAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var room = await _roomRepository.GetRandomAvailablePublicRoomAsync(now, cancellationToken)
            ?? throw new DomainException("NO_AVAILABLE_ROOMS", "No available public rooms found right now.");

        return MapSummary(room);
    }

    public async Task<RoomDetailResponse> GetRoomAsync(string roomCode, CancellationToken cancellationToken = default)
    {
        var room = await GetRequiredRoomAsync(roomCode, includeParticipants: true, cancellationToken);
        return MapDetail(room);
    }

    public async Task<RoomDetailResponse> JoinRoomAsync(
        string roomCode,
        GuestSessionContext guest,
        JoinRoomRequest request,
        CancellationToken cancellationToken = default)
    {
        var room = await GetRequiredRoomAsync(roomCode, includeParticipants: true, cancellationToken);
        var guestUser = await _guestUserRepository.GetByIdAsync(guest.GuestUserId, cancellationToken)
            ?? throw new DomainException("GUEST_NOT_FOUND", "Guest session not found.");

        var now = DateTimeOffset.UtcNow;
        guestUser.Touch(now);

        room.EnsureCanJoin(now, guestUser.Id);
        await EnsureNotInAnotherActiveRoomAsync(guestUser.Id, allowedRoomId: room.Id, now, cancellationToken);

        if (room.IsPasswordProtected())
        {
            if (string.IsNullOrWhiteSpace(request.Password) || !_passwordHasher.Verify(request.Password, room.PasswordHash!))
            {
                throw new DomainException("INVALID_ROOM_PASSWORD", "Invalid room password.");
            }
        }

        var existingParticipant = room.Participants.FirstOrDefault(p => p.GuestUserId == guestUser.Id && p.LeftAt is null);
        var isNewJoin = existingParticipant is null;
        if (isNewJoin)
        {
            var participant = new RoomParticipant(room.Id, guestUser.Id, now);
            room.AddParticipant(participant);
            await _roomRepository.AddParticipantAsync(participant, cancellationToken);
            room.ReevaluateCapacityStatus(now);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var updated = await GetRequiredRoomAsync(roomCode, includeParticipants: true, cancellationToken);
        if (isNewJoin)
        {
            var joinedDto = MapParticipants(updated).FirstOrDefault(p => p.GuestId == guest.GuestId);
            if (joinedDto is not null)
            {
                await _broadcaster.ParticipantJoinedAsync(updated.RoomCode, joinedDto, cancellationToken);
            }

            if (updated.RoomType == RoomType.Public)
            {
                await _broadcaster.RoomUpdatedAsync(MapSummary(updated), cancellationToken);
            }
        }

        return MapDetail(updated);
    }

    public async Task LeaveRoomAsync(string roomCode, GuestSessionContext guest, CancellationToken cancellationToken = default)
    {
        var room = await GetRequiredRoomAsync(roomCode, includeParticipants: true, cancellationToken);
        var now = DateTimeOffset.UtcNow;

        var activeParticipant = room.Participants.FirstOrDefault(p => p.GuestUserId == guest.GuestUserId && p.LeftAt is null);
        if (activeParticipant is null)
        {
            return;
        }

        activeParticipant.Leave(now);
        room.ReevaluateCapacityStatus(now);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        await _broadcaster.ParticipantLeftAsync(room.RoomCode, guest.GuestId, cancellationToken);
        if (room.RoomType == RoomType.Public)
        {
            await _broadcaster.RoomUpdatedAsync(MapSummary(room), cancellationToken);
        }
    }

    public async Task CloseRoomAsync(string roomCode, GuestSessionContext guest, CancellationToken cancellationToken = default)
    {
        var room = await GetRequiredRoomAsync(roomCode, includeParticipants: true, cancellationToken);
        var now = DateTimeOffset.UtcNow;

        room.Close(guest.GuestUserId, now);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        await _broadcaster.RoomClosedAsync(room.RoomCode, cancellationToken);
    }

    public async Task<IReadOnlyList<RoomSummaryResponse>> GetAllRoomsForAdminAsync(string? search, CancellationToken cancellationToken = default)
    {
        var rooms = await _roomRepository.GetAllRoomsAsync(search, cancellationToken);
        return rooms.Select(MapSummary).ToList();
    }

    public async Task DeleteRoomAsAdminAsync(string roomCode, CancellationToken cancellationToken = default)
    {
        var room = await GetRequiredRoomAsync(roomCode, includeParticipants: false, cancellationToken);
        var normalizedCode = room.RoomCode;

        _roomRepository.Remove(room);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        await _broadcaster.RoomClosedAsync(normalizedCode, cancellationToken);
    }

    public async Task<IReadOnlyList<ParticipantResponse>> GetParticipantsAsync(string roomCode, CancellationToken cancellationToken = default)
    {
        var room = await GetRequiredRoomAsync(roomCode, includeParticipants: true, cancellationToken);
        return MapParticipants(room);
    }

    public async Task<RealtimeKitTokenResponse> IssueRealtimeKitTokenAsync(
        string roomCode,
        GuestSessionContext guest,
        CancellationToken cancellationToken = default)
    {
        var room = await GetRequiredRoomAsync(roomCode, includeParticipants: true, cancellationToken);
        var now = DateTimeOffset.UtcNow;

        if (room.Status == RoomStatus.Closed)
        {
            throw new DomainException("ROOM_CLOSED", "This room has been closed.");
        }

        if (room.Status == RoomStatus.Expired || now >= room.ExpiresAt)
        {
            throw new DomainException("ROOM_EXPIRED", "This room has expired.");
        }

        var activeParticipant = room.Participants.FirstOrDefault(p => p.GuestUserId == guest.GuestUserId && p.LeftAt is null)
            ?? throw new DomainException("NOT_IN_ROOM", "You must join the room before requesting a voice token.");

        if (string.IsNullOrWhiteSpace(room.RealtimeKitMeetingId))
        {
            var meeting = await _realtimeKitService.CreateMeetingAsync($"{room.Name} ({room.RoomCode})", cancellationToken);
            room.AttachRealtimeKitMeetingId(meeting.MeetingId);
        }

        var isHost = room.CreatedByGuestId == guest.GuestUserId;
        var tokenResult = await _realtimeKitService.AddParticipantAsync(
            room.RealtimeKitMeetingId!,
            guest.GuestId,
            guest.Nickname,
            isHost,
            cancellationToken);

        activeParticipant.AttachRealtimeKitParticipantId(tokenResult.ParticipantId);
        activeParticipant.MarkConnected();
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new RealtimeKitTokenResponse(
            room.RoomCode,
            room.RealtimeKitMeetingId!,
            tokenResult.ParticipantId,
            tokenResult.AuthToken,
            tokenResult.ExpiresAt);
    }

    public async Task UpdateMuteStateAsync(
        string roomCode,
        GuestSessionContext guest,
        bool isMuted,
        CancellationToken cancellationToken = default)
    {
        var room = await GetRequiredRoomAsync(roomCode, includeParticipants: true, cancellationToken);
        var activeParticipant = room.Participants.FirstOrDefault(p => p.GuestUserId == guest.GuestUserId && p.LeftAt is null);
        if (activeParticipant is null)
        {
            return;
        }

        activeParticipant.SetMuted(isMuted);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        if (isMuted)
        {
            await _broadcaster.ParticipantMutedAsync(room.RoomCode, guest.GuestId, byHost: false, cancellationToken);
        }
        else
        {
            await _broadcaster.ParticipantUnmutedAsync(room.RoomCode, guest.GuestId, byHost: false, cancellationToken);
        }
    }

    public async Task HostSetParticipantMuteAsync(
        string roomCode,
        GuestSessionContext hostGuest,
        string targetGuestId,
        bool isMuted,
        CancellationToken cancellationToken = default)
    {
        var room = await GetRequiredRoomAsync(roomCode, includeParticipants: true, cancellationToken);
        if (room.CreatedByGuestId != hostGuest.GuestUserId)
        {
            throw new DomainException("UNAUTHORIZED_HOST_ACTION", "Only the room host can mute or unmute other participants.");
        }

        var normalizedTargetId = targetGuestId?.Trim();
        var targetParticipant = room.Participants.FirstOrDefault(
            p => p.LeftAt is null && string.Equals(p.GuestUser.GuestId, normalizedTargetId, StringComparison.OrdinalIgnoreCase))
            ?? throw new DomainException("PARTICIPANT_NOT_FOUND", "Participant is not currently in this room.");

        targetParticipant.SetMuted(isMuted);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        if (isMuted)
        {
            await _broadcaster.ParticipantMutedAsync(room.RoomCode, targetParticipant.GuestUser.GuestId, byHost: true, cancellationToken);
        }
        else
        {
            await _broadcaster.ParticipantUnmutedAsync(room.RoomCode, targetParticipant.GuestUser.GuestId, byHost: true, cancellationToken);
        }
    }

    private async Task<Room> GetRequiredRoomAsync(string roomCode, bool includeParticipants, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(roomCode))
        {
            throw new DomainException("INVALID_ROOM_CODE", "Room code is required.");
        }

        return await _roomRepository.GetByCodeAsync(roomCode.Trim().ToUpperInvariant(), includeParticipants, cancellationToken)
            ?? throw new DomainException("ROOM_NOT_FOUND", "Room not found.");
    }

    private async Task EnsureNotInAnotherActiveRoomAsync(
        Guid guestUserId,
        Guid? allowedRoomId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var activeRoom = await _roomRepository.GetActiveRoomForGuestAsync(guestUserId, now, cancellationToken);
        if (activeRoom is not null && activeRoom.Id != allowedRoomId)
        {
            throw new DomainException(
                "ALREADY_IN_ANOTHER_ROOM",
                $"You are already in room '{activeRoom.RoomCode}' ({activeRoom.Name}). Please leave your current room before joining another one.");
        }
    }

    private async Task<string> GenerateUniqueRoomCodeAsync(CancellationToken cancellationToken)
    {
        var buffer = new char[8];
        for (var attempt = 0; attempt < 10; attempt++)
        {
            for (var i = 0; i < buffer.Length; i++)
            {
                buffer[i] = RoomCodeAlphabet[RandomNumberGenerator.GetInt32(RoomCodeAlphabet.Length)];
            }

            var code = new string(buffer);
            if (!await _roomRepository.RoomCodeExistsAsync(code, cancellationToken))
            {
                return code;
            }
        }

        throw new DomainException("ROOM_CODE_GENERATION_FAILED", "Could not generate a unique room code. Please try again.");
    }

    private static RoomSummaryResponse MapSummary(Room room) => new(
        room.RoomCode,
        room.Name,
        room.Description,
        room.ActiveParticipantCount(),
        room.MaxParticipants,
        room.RoomType.ToString(),
        room.Status.ToString(),
        room.IsPasswordProtected(),
        room.CreatedAt,
        room.ExpiresAt);

    private static RoomDetailResponse MapDetail(Room room) => new(
        room.RoomCode,
        room.Name,
        room.Description,
        room.CreatedByGuest.GuestId,
        room.ActiveParticipantCount(),
        room.MaxParticipants,
        room.RoomType.ToString(),
        room.Status.ToString(),
        room.IsPasswordProtected(),
        room.CreatedAt,
        room.ExpiresAt,
        MapParticipants(room));

    private static IReadOnlyList<ParticipantResponse> MapParticipants(Room room) =>
        room.Participants
            .Where(p => p.LeftAt is null)
            .OrderBy(p => p.JoinedAt)
            .Select(p => new ParticipantResponse(
                p.GuestUser.GuestId,
                p.GuestUser.Nickname,
                p.IsMuted,
                p.ConnectionStatus.ToString(),
                p.JoinedAt,
                p.GuestUserId == room.CreatedByGuestId))
            .ToList();
}
