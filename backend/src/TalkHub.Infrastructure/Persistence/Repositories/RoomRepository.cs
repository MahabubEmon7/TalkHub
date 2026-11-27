using Microsoft.EntityFrameworkCore;
using TalkHub.Application.Interfaces;
using TalkHub.Domain.Entities;
using TalkHub.Domain.Enums;

namespace TalkHub.Infrastructure.Persistence.Repositories;

public sealed class RoomRepository : IRoomRepository
{
    private readonly TalkHubDbContext _dbContext;

    public RoomRepository(TalkHubDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<Room?> GetByCodeAsync(string roomCode, bool includeParticipants = false, CancellationToken cancellationToken = default)
    {
        IQueryable<Room> query = _dbContext.Rooms.Include(r => r.CreatedByGuest);

        if (includeParticipants)
        {
            query = query
                .Include(r => r.Participants)
                .ThenInclude(p => p.GuestUser);
        }

        return query.FirstOrDefaultAsync(r => r.RoomCode == roomCode, cancellationToken);
    }

    public async Task<IReadOnlyList<Room>> GetPublicActiveRoomsAsync(
        string? search,
        bool excludeFull,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.Rooms
            .AsNoTracking()
            .Include(r => r.Participants.Where(p => p.LeftAt == null))
            .Where(r => r.RoomType == RoomType.Public && r.ExpiresAt > now);

        query = excludeFull
            ? query.Where(r => r.Status == RoomStatus.Active)
            : query.Where(r => r.Status == RoomStatus.Active || r.Status == RoomStatus.Full);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(r => EF.Functions.ILike(r.Name, term) || EF.Functions.ILike(r.Description, term));
        }

        return await query
            .OrderByDescending(r => r.CreatedAt)
            .Take(50)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Room>> GetAllRoomsAsync(
        string? search,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.Rooms
            .AsNoTracking()
            .Include(r => r.Participants.Where(p => p.LeftAt == null))
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(r =>
                EF.Functions.ILike(r.Name, term) ||
                EF.Functions.ILike(r.Description, term) ||
                EF.Functions.ILike(r.RoomCode, term));
        }

        return await query
            .OrderByDescending(r => r.CreatedAt)
            .Take(200)
            .ToListAsync(cancellationToken);
    }

    public async Task<Room?> GetRandomAvailablePublicRoomAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var candidates = await _dbContext.Rooms
            .AsNoTracking()
            .Include(r => r.Participants.Where(p => p.LeftAt == null))
            .Where(r =>
                r.RoomType == RoomType.Public &&
                r.Status == RoomStatus.Active &&
                r.PasswordHash == null &&
                r.ExpiresAt > now)
            .OrderBy(r => Guid.NewGuid())
            .Take(1)
            .ToListAsync(cancellationToken);

        return candidates.FirstOrDefault();
    }

    public Task<Room?> GetActiveRoomForGuestAsync(
        Guid guestUserId,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.Rooms
            .AsNoTracking()
            .Where(r =>
                r.Status != RoomStatus.Closed &&
                r.Status != RoomStatus.Expired &&
                r.ExpiresAt > now &&
                r.Participants.Any(p => p.GuestUserId == guestUserId && p.LeftAt == null))
            .OrderByDescending(r => r.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<bool> RoomCodeExistsAsync(string roomCode, CancellationToken cancellationToken = default) =>
        _dbContext.Rooms.AnyAsync(r => r.RoomCode == roomCode, cancellationToken);

    public async Task AddAsync(Room room, CancellationToken cancellationToken = default) =>
        await _dbContext.Rooms.AddAsync(room, cancellationToken);

    public async Task AddParticipantAsync(RoomParticipant participant, CancellationToken cancellationToken = default) =>
        await _dbContext.RoomParticipants.AddAsync(participant, cancellationToken);

    public void Remove(Room room) =>
        _dbContext.Rooms.Remove(room);
}
