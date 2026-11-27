namespace TalkHub.Application.Interfaces;

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string passwordHash);
}

public interface IGuestSessionTokenService
{
    (string Token, DateTimeOffset ExpiresAt) CreateToken(string guestId);
    bool TryValidateToken(string token, out string guestId);
}
