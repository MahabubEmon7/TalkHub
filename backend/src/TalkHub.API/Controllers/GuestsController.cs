using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TalkHub.API.Authentication;
using TalkHub.Application.Common;
using TalkHub.Application.DTOs;
using TalkHub.Application.Interfaces;
using TalkHub.Application.Services;

namespace TalkHub.API.Controllers;

[ApiController]
[Route("api/guests")]
public sealed class GuestsController : ControllerBase
{
    private readonly IGuestSessionService _guestSessionService;
    private readonly IGuestSessionTokenService _tokenService;

    public GuestsController(
        IGuestSessionService guestSessionService,
        IGuestSessionTokenService tokenService)
    {
        _guestSessionService = guestSessionService;
        _tokenService = tokenService;
    }

    [HttpPost("session")]
    [EnableRateLimiting("guest-session")]
    public async Task<ActionResult<ApiResponse<GuestSessionResponse>>> CreateOrUpdateSession(
        [FromBody] CreateGuestSessionRequest request,
        CancellationToken cancellationToken)
    {
        string? existingGuestId = null;
        if (Request.Headers.TryGetValue(GuestSessionAuthenticationHandler.HeaderName, out var headerToken) &&
            _tokenService.TryValidateToken(headerToken.ToString(), out var parsedGuestId))
        {
            existingGuestId = parsedGuestId;
        }
        else if (Request.Cookies.TryGetValue(GuestSessionAuthenticationHandler.CookieName, out var cookieToken) &&
                 _tokenService.TryValidateToken(cookieToken, out var cookieGuestId))
        {
            existingGuestId = cookieGuestId;
        }

        var response = await _guestSessionService.CreateOrUpdateSessionAsync(existingGuestId, request, cancellationToken);

        Response.Cookies.Append(GuestSessionAuthenticationHandler.CookieName, response.SessionToken, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = Request.IsHttps,
            Expires = response.ExpiresAt
        });

        return Ok(ApiResponse<GuestSessionResponse>.Ok(response));
    }

    [HttpGet("session")]
    [Authorize]
    public ActionResult<ApiResponse<GuestSessionContext>> GetCurrentSession()
    {
        var session = HttpContext.GetRequiredGuestSession();
        return Ok(ApiResponse<GuestSessionContext>.Ok(session));
    }
}
