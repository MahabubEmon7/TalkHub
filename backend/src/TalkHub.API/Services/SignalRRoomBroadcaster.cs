using Microsoft.AspNetCore.SignalR;
using TalkHub.API.Hubs;
using TalkHub.Application.DTOs;
using TalkHub.Application.Interfaces;

namespace TalkHub.API.Services;

public sealed class SignalRRoomBroadcaster : IRoomBroadcaster
{
    private readonly IHubContext<RoomHub> _hubContext;

    public SignalRRoomBroadcaster(IHubContext<RoomHub> hubContext)
    {
        _hubContext = hubContext;
    }

    public Task RoomCreatedAsync(RoomSummaryResponse room, CancellationToken cancellationToken = default) =>
        _hubContext.Clients.Group(RoomHub.LobbyGroup)
            .SendAsync("RoomCreated", room, cancellationToken);

    public Task RoomUpdatedAsync(RoomSummaryResponse room, CancellationToken cancellationToken = default) =>
        _hubContext.Clients.Groups(RoomHub.LobbyGroup, RoomHub.GetRoomGroup(room.RoomCode))
            .SendAsync("RoomUpdated", room, cancellationToken);

    public Task RoomClosedAsync(string roomCode, CancellationToken cancellationToken = default) =>
        _hubContext.Clients.Groups(RoomHub.LobbyGroup, RoomHub.GetRoomGroup(roomCode))
            .SendAsync("RoomClosed", new { roomCode = roomCode.ToUpperInvariant() }, cancellationToken);

    public Task ParticipantJoinedAsync(string roomCode, ParticipantResponse participant, CancellationToken cancellationToken = default) =>
        _hubContext.Clients.Group(RoomHub.GetRoomGroup(roomCode))
            .SendAsync("ParticipantJoined", participant, cancellationToken);

    public Task ParticipantLeftAsync(string roomCode, string guestId, CancellationToken cancellationToken = default) =>
        _hubContext.Clients.Group(RoomHub.GetRoomGroup(roomCode))
            .SendAsync("ParticipantLeft", new { guestId }, cancellationToken);

    public Task ParticipantMutedAsync(string roomCode, string guestId, bool byHost = false, CancellationToken cancellationToken = default) =>
        _hubContext.Clients.Group(RoomHub.GetRoomGroup(roomCode))
            .SendAsync("ParticipantMuted", new { guestId, byHost }, cancellationToken);

    public Task ParticipantUnmutedAsync(string roomCode, string guestId, bool byHost = false, CancellationToken cancellationToken = default) =>
        _hubContext.Clients.Group(RoomHub.GetRoomGroup(roomCode))
            .SendAsync("ParticipantUnmuted", new { guestId, byHost }, cancellationToken);
}
