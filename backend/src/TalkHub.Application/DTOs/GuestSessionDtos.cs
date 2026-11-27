using System.ComponentModel.DataAnnotations;

namespace TalkHub.Application.DTOs;

public sealed record CreateGuestSessionRequest(
    [Required, StringLength(32, MinimumLength = 2)]
    string Nickname);

public sealed record GuestSessionResponse(
    string GuestId,
    string Nickname,
    string SessionToken,
    DateTimeOffset ExpiresAt);
