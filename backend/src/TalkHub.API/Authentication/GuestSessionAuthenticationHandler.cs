using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using TalkHub.Application.Common;
using TalkHub.Application.Interfaces;
using TalkHub.Application.Services;

namespace TalkHub.API.Authentication;

public sealed class GuestSessionAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "GuestSession";
    public const string HeaderName = "X-Guest-Token";
    public const string CookieName = "talkhub_guest";
    public const string ContextItemKey = "TalkHub.GuestSession";

    private readonly IGuestSessionTokenService _tokenService;
    private readonly IGuestSessionService _guestSessionService;

    public GuestSessionAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IGuestSessionTokenService tokenService,
        IGuestSessionService guestSessionService)
        : base(options, logger, encoder)
    {
        _tokenService = tokenService;
        _guestSessionService = guestSessionService;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = ExtractToken(Request);
        if (string.IsNullOrWhiteSpace(token))
        {
            return AuthenticateResult.NoResult();
        }

        if (!_tokenService.TryValidateToken(token, out var guestId))
        {
            return AuthenticateResult.Fail("Invalid or expired guest session token.");
        }

        var session = await _guestSessionService.ValidateSessionAsync(guestId, Context.RequestAborted);
        if (session is null)
        {
            return AuthenticateResult.Fail("Guest session does not exist.");
        }

        Context.Items[ContextItemKey] = session;

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, session.GuestId),
            new Claim(ClaimTypes.Name, session.Nickname),
            new Claim("guest_user_id", session.GuestUserId.ToString())
        };

        var identity = new ClaimsIdentity(claims, SchemeName);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, SchemeName);

        return AuthenticateResult.Success(ticket);
    }

    private static string? ExtractToken(HttpRequest request)
    {
        if (request.Headers.TryGetValue(HeaderName, out var headerValues))
        {
            var headerToken = headerValues.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(headerToken))
            {
                return headerToken.Trim();
            }
        }

        // SignalR WebSockets pass token via query string ?access_token=...
        if (request.Query.TryGetValue("access_token", out var queryToken) &&
            !string.IsNullOrWhiteSpace(queryToken))
        {
            return queryToken.ToString().Trim();
        }

        if (request.Cookies.TryGetValue(CookieName, out var cookieToken) &&
            !string.IsNullOrWhiteSpace(cookieToken))
        {
            return cookieToken.Trim();
        }

        return null;
    }
}

public static class HttpContextGuestExtensions
{
    public static GuestSessionContext GetRequiredGuestSession(this HttpContext context)
    {
        if (context.Items.TryGetValue(GuestSessionAuthenticationHandler.ContextItemKey, out var value) &&
            value is GuestSessionContext session)
        {
            return session;
        }

        throw new UnauthorizedAccessException("Guest session is not authenticated.");
    }
}
