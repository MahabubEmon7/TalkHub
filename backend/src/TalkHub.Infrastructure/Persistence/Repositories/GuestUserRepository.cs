using Microsoft.EntityFrameworkCore;
using TalkHub.Application.Interfaces;
using TalkHub.Domain.Entities;
using TalkHub.Infrastructure.Persistence;

namespace TalkHub.Infrastructure.Persistence.Repositories;

public sealed class GuestUserRepository : IGuestUserRepository
{
    private readonly TalkHubDbContext _dbContext;

    public GuestUserRepository(TalkHubDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<GuestUser?> GetByGuestIdAsync(string guestId, CancellationToken cancellationToken = default) =>
        _dbContext.GuestUsers.FirstOrDefaultAsync(g => g.GuestId == guestId, cancellationToken);

    public Task<GuestUser?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _dbContext.GuestUsers.FirstOrDefaultAsync(g => g.Id == id, cancellationToken);

    public async Task AddAsync(GuestUser guestUser, CancellationToken cancellationToken = default) =>
        await _dbContext.GuestUsers.AddAsync(guestUser, cancellationToken);
}
