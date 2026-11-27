using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using TalkHub.API.Authentication;
using TalkHub.Application.Services;

namespace TalkHub.API.Hubs;

[Authorize]
public sealed class RoomHub : Hub
{
    public const string LobbyGroup = "lobby";

    private readonly IRoomService _roomService;

    public RoomHub(IRoomService roomService)
    {
        _roomService = roomService;
    }

    public static string GetRoomGroup(string roomCode) => $"room:{roomCode.Trim().ToUpperInvariant()}";

    public async Task SubscribeLobby()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, LobbyGroup);
    }

    public async Task UnsubscribeLobby()
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, LobbyGroup);
    }

    public async Task JoinRoomGroup(string roomCode)
    {
        var guest = Context.GetHttpContext()?.GetRequiredGuestSession()
            ?? throw new HubException("Guest session not found.");

        var participants = await _roomService.GetParticipantsAsync(roomCode, Context.ConnectionAborted);
        if (participants.All(p => p.GuestId != guest.GuestId))
        {
            throw new HubException("You must join the room via REST API before subscribing to room events.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GetRoomGroup(roomCode));
    }

    public async Task LeaveRoomGroup(string roomCode)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, GetRoomGroup(roomCode));
    }

    public async Task SetMuteState(string roomCode, bool isMuted)
    {
        var guest = Context.GetHttpContext()?.GetRequiredGuestSession()
            ?? throw new HubException("Guest session not found.");

        await _roomService.UpdateMuteStateAsync(roomCode, guest, isMuted, Context.ConnectionAborted);
    }

    public async Task MuteParticipant(string roomCode, string targetGuestId, bool isMuted)
    {
        var guest = Context.GetHttpContext()?.GetRequiredGuestSession()
            ?? throw new HubException("Guest session not found.");

        await _roomService.HostSetParticipantMuteAsync(roomCode, guest, targetGuestId, isMuted, Context.ConnectionAborted);
    }
}
