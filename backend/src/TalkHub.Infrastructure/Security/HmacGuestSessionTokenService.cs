using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using TalkHub.Application.Interfaces;

namespace TalkHub.Infrastructure.Security;

public sealed class GuestSessionOptions
{
    public const string SectionName = "GuestSession";
    public string SigningSecret { get; set; } = "TalkHub-Dev-Guest-Signing-Secret-Change-In-Production-32Bytes!";
    public int ExpirationHours { get; set; } = 24;
}

public sealed class HmacGuestSessionTokenService : IGuestSessionTokenService
{
    private readonly byte[] _secretBytes;
    private readonly TimeSpan _ttl;

    public HmacGuestSessionTokenService(IOptions<GuestSessionOptions> options)
    {
        _secretBytes = Encoding.UTF8.GetBytes(options.Value.SigningSecret);
        _ttl = TimeSpan.FromHours(Math.Clamp(options.Value.ExpirationHours, 1, 168));
    }

    public (string Token, DateTimeOffset ExpiresAt) CreateToken(string guestId)
    {
        var expiresAt = DateTimeOffset.UtcNow.Add(_ttl);
        var payload = $"{guestId}.{expiresAt.ToUnixTimeSeconds()}";
        var signature = ComputeSignature(payload);
        return ($"{payload}.{signature}", expiresAt);
    }

    public bool TryValidateToken(string token, out string guestId)
    {
        guestId = string.Empty;
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var parts = token.Split('.');
        if (parts.Length != 3 || !long.TryParse(parts[1], out var expiresUnix))
        {
            return false;
        }

        if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() > expiresUnix)
        {
            return false;
        }

        var payload = $"{parts[0]}.{parts[1]}";
        var expectedSig = ComputeSignature(payload);

        var actualBytes = Encoding.UTF8.GetBytes(parts[2]);
        var expectedBytes = Encoding.UTF8.GetBytes(expectedSig);

        if (actualBytes.Length != expectedBytes.Length ||
            !CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes))
        {
            return false;
        }

        guestId = parts[0];
        return true;
    }

    private string ComputeSignature(string payload)
    {
        using var hmac = new HMACSHA256(_secretBytes);
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
        return Convert.ToBase64String(hash)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }
}
