using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TalkHub.API.Authentication;
using TalkHub.Application.Common;
using TalkHub.Application.DTOs;
using TalkHub.Application.Services;

namespace TalkHub.API.Controllers;

[ApiController]
[Route("api/rooms")]
public sealed class RoomsController : ControllerBase
{
    private readonly IRoomService _roomService;

    public RoomsController(IRoomService roomService)
    {
        _roomService = roomService;
    }

    [HttpPost]
    [Authorize]
    [EnableRateLimiting("room-create")]
    public async Task<ActionResult<ApiResponse<RoomDetailResponse>>> CreateRoom(
        [FromBody] CreateRoomRequest request,
        CancellationToken cancellationToken)
    {
        var guest = HttpContext.GetRequiredGuestSession();
        var room = await _roomService.CreateRoomAsync(guest, request, cancellationToken);
        return CreatedAtAction(nameof(GetRoom), new { roomCode = room.RoomCode }, ApiResponse<RoomDetailResponse>.Ok(room));
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<RoomSummaryResponse>>>> GetPublicRooms(
        [FromQuery] string? search = null,
        [FromQuery] bool excludeFull = false,
        CancellationToken cancellationToken = default)
    {
        var rooms = await _roomService.GetPublicRoomsAsync(search, excludeFull, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<RoomSummaryResponse>>.Ok(rooms));
    }

    [HttpGet("random")]
    public async Task<ActionResult<ApiResponse<RoomSummaryResponse>>> GetRandomRoom(CancellationToken cancellationToken)
    {
        var room = await _roomService.GetRandomAvailableRoomAsync(cancellationToken);
        return Ok(ApiResponse<RoomSummaryResponse>.Ok(room));
    }

    [HttpGet("{roomCode}")]
    public async Task<ActionResult<ApiResponse<RoomDetailResponse>>> GetRoom(
        string roomCode,
        CancellationToken cancellationToken)
    {
        var room = await _roomService.GetRoomAsync(roomCode, cancellationToken);
        return Ok(ApiResponse<RoomDetailResponse>.Ok(room));
    }

    [HttpPost("{roomCode}/join")]
    [Authorize]
    [EnableRateLimiting("room-join")]
    public async Task<ActionResult<ApiResponse<RoomDetailResponse>>> JoinRoom(
        string roomCode,
        [FromBody] JoinRoomRequest? request,
        CancellationToken cancellationToken)
    {
        var guest = HttpContext.GetRequiredGuestSession();
        var room = await _roomService.JoinRoomAsync(roomCode, guest, request ?? new JoinRoomRequest(), cancellationToken);
        return Ok(ApiResponse<RoomDetailResponse>.Ok(room));
    }

    [HttpPost("{roomCode}/leave")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<object>>> LeaveRoom(
        string roomCode,
        CancellationToken cancellationToken)
    {
        var guest = HttpContext.GetRequiredGuestSession();
        await _roomService.LeaveRoomAsync(roomCode, guest, cancellationToken);
        return Ok(ApiResponse<object>.Ok(new { roomCode = roomCode.ToUpperInvariant(), left = true }));
    }

    [HttpPost("{roomCode}/close")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<object>>> CloseRoom(
        string roomCode,
        CancellationToken cancellationToken)
    {
        var guest = HttpContext.GetRequiredGuestSession();
        await _roomService.CloseRoomAsync(roomCode, guest, cancellationToken);
        return Ok(ApiResponse<object>.Ok(new { roomCode = roomCode.ToUpperInvariant(), closed = true }));
    }

    [HttpGet("{roomCode}/participants")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ParticipantResponse>>>> GetParticipants(
        string roomCode,
        CancellationToken cancellationToken)
    {
        var participants = await _roomService.GetParticipantsAsync(roomCode, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<ParticipantResponse>>.Ok(participants));
    }

    [HttpPost("{roomCode}/token")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<RealtimeKitTokenResponse>>> IssueToken(
        string roomCode,
        CancellationToken cancellationToken)
    {
        var guest = HttpContext.GetRequiredGuestSession();
        var token = await _roomService.IssueRealtimeKitTokenAsync(roomCode, guest, cancellationToken);
        return Ok(ApiResponse<RealtimeKitTokenResponse>.Ok(token));
    }
}
