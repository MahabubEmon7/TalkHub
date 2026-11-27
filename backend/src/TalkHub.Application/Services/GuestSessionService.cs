using System.Security.Cryptography;
using System.Text.RegularExpressions;
using TalkHub.Application.Common;
using TalkHub.Application.DTOs;
using TalkHub.Application.Interfaces;
using TalkHub.Domain.Entities;
using TalkHub.Domain.Exceptions;

namespace TalkHub.Application.Services;

public interface IGuestSessionService
{
    Task<GuestSessionResponse> CreateOrUpdateSessionAsync(string? existingGuestId, CreateGuestSessionRequest request, CancellationToken cancellationToken = default);
    Task<GuestSessionContext?> ValidateSessionAsync(string guestId, CancellationToken cancellationToken = default);
}

public sealed partial class GuestSessionService : IGuestSessionService
{
    private readonly IGuestUserRepository _guestUserRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IGuestSessionTokenService _tokenService;

    [GeneratedRegex(@"^[\p{L}\p{N}_\-\. ]{2,32}$")]
    private static partial Regex NicknamePattern();

    public GuestSessionService(
        IGuestUserRepository guestUserRepository,
        IUnitOfWork unitOfWork,
        IGuestSessionTokenService tokenService)
    {
        _guestUserRepository = guestUserRepository;
        _unitOfWork = unitOfWork;
        _tokenService = tokenService;
    }

    public async Task<GuestSessionResponse> CreateOrUpdateSessionAsync(
        string? existingGuestId,
        CreateGuestSessionRequest request,
        CancellationToken cancellationToken = default)
    {
        var nickname = SanitizeNickname(request.Nickname);
        var now = DateTimeOffset.UtcNow;

        GuestUser? guest = null;
        if (!string.IsNullOrWhiteSpace(existingGuestId))
        {
            guest = await _guestUserRepository.GetByGuestIdAsync(existingGuestId, cancellationToken);
        }

        if (guest is null)
        {
            var newGuestId = $"gst_{Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant()}";
            guest = new GuestUser(newGuestId, nickname, now);
            await _guestUserRepository.AddAsync(guest, cancellationToken);
        }
        else
        {
            guest.UpdateNickname(nickname, now);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var (token, expiresAt) = _tokenService.CreateToken(guest.GuestId);
        return new GuestSessionResponse(guest.GuestId, guest.Nickname, token, expiresAt);
    }

    public async Task<GuestSessionContext?> ValidateSessionAsync(string guestId, CancellationToken cancellationToken = default)
    {
        var guest = await _guestUserRepository.GetByGuestIdAsync(guestId, cancellationToken);
        if (guest is null)
        {
            return null;
        }

        return new GuestSessionContext(guest.Id, guest.GuestId, guest.Nickname);
    }

    private static string SanitizeNickname(string rawNickname)
    {
        var trimmed = (rawNickname ?? string.Empty).Trim();
        if (!NicknamePattern().IsMatch(trimmed))
        {
            throw new DomainException(
                "INVALID_NICKNAME",
                "Nickname must be 2-32 characters and contain only letters, numbers, spaces, '.', '-', or '_'.");
        }

        return trimmed;
    }
}
