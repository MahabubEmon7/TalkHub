using TalkHub.Domain.Exceptions;

namespace TalkHub.Domain.Entities;

public sealed class GuestUser
{
    public Guid Id { get; private set; }
    public string GuestId { get; private set; } = string.Empty;
    public string Nickname { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset LastActiveAt { get; private set; }

    private GuestUser() { }

    public GuestUser(string guestId, string nickname, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(guestId))
        {
            throw new DomainException("INVALID_GUEST_ID", "Guest ID cannot be empty.");
        }

        Id = Guid.NewGuid();
        GuestId = guestId.Trim();
        Nickname = ValidateNickname(nickname);
        CreatedAt = now;
        LastActiveAt = now;
    }

    public void UpdateNickname(string nickname, DateTimeOffset now)
    {
        Nickname = ValidateNickname(nickname);
        LastActiveAt = now;
    }

    public void Touch(DateTimeOffset now)
    {
        LastActiveAt = now;
    }

    private static string ValidateNickname(string nickname)
    {
        var trimmed = nickname?.Trim() ?? string.Empty;
        if (trimmed.Length is < 2 or > 32)
        {
            throw new DomainException("INVALID_NICKNAME", "Nickname must be between 2 and 32 characters.");
        }

        return trimmed;
    }
}
