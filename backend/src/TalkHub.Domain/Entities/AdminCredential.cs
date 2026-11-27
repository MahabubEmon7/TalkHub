namespace TalkHub.Domain.Entities;

public sealed class AdminCredential
{
    public Guid Id { get; private set; }
    public string Username { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; private set; }

    private AdminCredential()
    {
    }

    public AdminCredential(string username, string passwordHash, DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        Username = username.Trim();
        PasswordHash = passwordHash;
        UpdatedAt = now;
    }

    public void Update(string username, string passwordHash, DateTimeOffset now)
    {
        Username = username.Trim();
        PasswordHash = passwordHash;
        UpdatedAt = now;
    }
}
