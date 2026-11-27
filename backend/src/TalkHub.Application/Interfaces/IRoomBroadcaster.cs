using TalkHub.Application.DTOs;

namespace TalkHub.Application.Interfaces;

public interface IRoomBroadcaster
{
    Task RoomCreatedAsync(RoomSummaryResponse room, CancellationToken cancellationToken = default);
    Task RoomUpdatedAsync(RoomSummaryResponse room, CancellationToken cancellationToken = default);
    Task RoomClosedAsync(string roomCode, CancellationToken cancellationToken = default);
    Task ParticipantJoinedAsync(string roomCode, ParticipantResponse participant, CancellationToken cancellationToken = default);
    Task ParticipantLeftAsync(string roomCode, string guestId, CancellationToken cancellationToken = default);
    Task ParticipantMutedAsync(string roomCode, string guestId, bool byHost = false, CancellationToken cancellationToken = default);
    Task ParticipantUnmutedAsync(string roomCode, string guestId, bool byHost = false, CancellationToken cancellationToken = default);
}
