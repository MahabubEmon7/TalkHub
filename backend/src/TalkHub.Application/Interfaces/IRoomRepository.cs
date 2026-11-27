using TalkHub.Domain.Entities;

namespace TalkHub.Application.Interfaces;

public interface IRoomRepository
{
    Task<Room?> GetByCodeAsync(string roomCode, bool includeParticipants = false, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Room>> GetPublicActiveRoomsAsync(string? search, bool excludeFull, DateTimeOffset now, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Room>> GetAllRoomsAsync(string? search, CancellationToken cancellationToken = default);
    Task<Room?> GetRandomAvailablePublicRoomAsync(DateTimeOffset now, CancellationToken cancellationToken = default);
    Task<Room?> GetActiveRoomForGuestAsync(Guid guestUserId, DateTimeOffset now, CancellationToken cancellationToken = default);
    Task<bool> RoomCodeExistsAsync(string roomCode, CancellationToken cancellationToken = default);
    Task AddAsync(Room room, CancellationToken cancellationToken = default);
    Task AddParticipantAsync(RoomParticipant participant, CancellationToken cancellationToken = default);
    void Remove(Room room);
}
