using TalkHub.Domain.Entities;

namespace TalkHub.Application.Interfaces;

public interface IGuestUserRepository
{
    Task<GuestUser?> GetByGuestIdAsync(string guestId, CancellationToken cancellationToken = default);
    Task<GuestUser?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task AddAsync(GuestUser guestUser, CancellationToken cancellationToken = default);
}
