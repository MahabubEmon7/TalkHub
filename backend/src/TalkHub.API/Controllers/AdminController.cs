using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TalkHub.Application.Common;
using TalkHub.Application.DTOs;
using TalkHub.Application.Interfaces;
using TalkHub.Application.Services;
using TalkHub.Domain.Entities;
using TalkHub.Infrastructure.Persistence;

namespace TalkHub.API.Controllers;

[ApiController]
[Route("api/admin")]
public sealed class AdminController : ControllerBase
{
    private const string AdminTokenHeader = "X-Admin-Token";
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(12);

    private readonly IRoomService _roomService;
    private readonly TalkHubDbContext _dbContext;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IConfiguration _configuration;

    public AdminController(
        IRoomService roomService,
        TalkHubDbContext dbContext,
        IPasswordHasher passwordHasher,
        IConfiguration configuration)
    {
        _roomService = roomService;
        _dbContext = dbContext;
        _passwordHasher = passwordHasher;
        _configuration = configuration;
    }

    public sealed record AdminLoginRequest(string Username, string Password);
    public sealed record AdminLoginResponse(string Token, string Username, DateTimeOffset ExpiresAt);
    public sealed record UpdateAdminCredentialsRequest(string CurrentPassword, string NewUsername, string NewPassword);
    private sealed record AdminTokenPayload(string Sub, long Exp);

    [HttpPost("login")]
    public async Task<ActionResult<ApiResponse<AdminLoginResponse>>> Login(
        [FromBody] AdminLoginRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
        {
            return Unauthorized(ApiResponse<AdminLoginResponse>.Fail("ADMIN_INVALID_CREDENTIALS", "Username and password are required."));
        }

        var admin = await EnsureAdminCredentialAsync(cancellationToken);
        if (admin is null)
        {
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                ApiResponse<AdminLoginResponse>.Fail("ADMIN_NOT_CONFIGURED", "Admin credentials are not configured on the server."));
        }

        var userMatch = FixedTimeEquals(admin.Username, request.Username.Trim());
        var passMatch = _passwordHasher.Verify(request.Password, admin.PasswordHash);

        if (!userMatch || !passMatch)
        {
            return Unauthorized(ApiResponse<AdminLoginResponse>.Fail("ADMIN_INVALID_CREDENTIALS", "Invalid username or password."));
        }

        var expiresAt = DateTimeOffset.UtcNow.Add(TokenLifetime);
        var token = IssueToken(admin.Username, expiresAt);
        return Ok(ApiResponse<AdminLoginResponse>.Ok(new AdminLoginResponse(token, admin.Username, expiresAt)));
    }

    [HttpPut("credentials")]
    public async Task<ActionResult<ApiResponse<AdminLoginResponse>>> UpdateCredentials(
        [FromBody] UpdateAdminCredentialsRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!IsAuthorizedAdmin(out var errorResult))
        {
            return errorResult!;
        }

        var newUsername = request.NewUsername?.Trim() ?? string.Empty;
        if (newUsername.Length < 2 || newUsername.Length > 64)
        {
            return BadRequest(ApiResponse<AdminLoginResponse>.Fail("INVALID_USERNAME", "Username must be between 2 and 64 characters."));
        }

        if (string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < 6)
        {
            return BadRequest(ApiResponse<AdminLoginResponse>.Fail("INVALID_PASSWORD", "New password must be at least 6 characters."));
        }

        var admin = await EnsureAdminCredentialAsync(cancellationToken);
        if (admin is null)
        {
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                ApiResponse<AdminLoginResponse>.Fail("ADMIN_NOT_CONFIGURED", "Admin credentials are not configured."));
        }

        if (!_passwordHasher.Verify(request.CurrentPassword ?? string.Empty, admin.PasswordHash))
        {
            return Unauthorized(ApiResponse<AdminLoginResponse>.Fail("INVALID_CURRENT_PASSWORD", "Current password is incorrect."));
        }

        var now = DateTimeOffset.UtcNow;
        admin.Update(newUsername, _passwordHasher.Hash(request.NewPassword), now);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var expiresAt = now.Add(TokenLifetime);
        var token = IssueToken(admin.Username, expiresAt);
        return Ok(ApiResponse<AdminLoginResponse>.Ok(new AdminLoginResponse(token, admin.Username, expiresAt)));
    }

    [HttpGet("rooms")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<RoomSummaryResponse>>>> GetAllRooms(
        [FromQuery] string? search = null,
        CancellationToken cancellationToken = default)
    {
        if (!IsAuthorizedAdmin(out var errorResult))
        {
            return errorResult!;
        }

        var rooms = await _roomService.GetAllRoomsForAdminAsync(search, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<RoomSummaryResponse>>.Ok(rooms));
    }

    [HttpDelete("rooms/{roomCode}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteRoom(
        string roomCode,
        CancellationToken cancellationToken = default)
    {
        if (!IsAuthorizedAdmin(out var errorResult))
        {
            return errorResult!;
        }

        await _roomService.DeleteRoomAsAdminAsync(roomCode, cancellationToken);
        return Ok(ApiResponse<object>.Ok(new { roomCode = roomCode.ToUpperInvariant(), deleted = true }));
    }

    private async Task<AdminCredential?> EnsureAdminCredentialAsync(CancellationToken cancellationToken)
    {
        var existing = await _dbContext.AdminCredentials.FirstOrDefaultAsync(cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var configuredUser = _configuration["Admin:Username"];
        var configuredPass = _configuration["Admin:Password"];
        if (string.IsNullOrWhiteSpace(configuredUser) || string.IsNullOrWhiteSpace(configuredPass))
        {
            return null;
        }

        var seeded = new AdminCredential(configuredUser, _passwordHasher.Hash(configuredPass), DateTimeOffset.UtcNow);
        await _dbContext.AdminCredentials.AddAsync(seeded, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return seeded;
    }

    private string IssueToken(string username, DateTimeOffset expiresAt)
    {
        var payloadJson = JsonSerializer.Serialize(new AdminTokenPayload(username, expiresAt.ToUnixTimeSeconds()));
        var payloadPart = Base64UrlEncode(Encoding.UTF8.GetBytes(payloadJson));
        var sigPart = Base64UrlEncode(ComputeSignature(payloadPart));
        return $"{payloadPart}.{sigPart}";
    }

    private bool IsAuthorizedAdmin(out ActionResult? errorResult)
    {
        var token = Request.Headers[AdminTokenHeader].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(token))
        {
            errorResult = Unauthorized(ApiResponse<object>.Fail("ADMIN_UNAUTHORIZED", "Admin login is required."));
            return false;
        }

        var parts = token.Split('.');
        if (parts.Length != 2)
        {
            errorResult = Unauthorized(ApiResponse<object>.Fail("ADMIN_INVALID_TOKEN", "Invalid admin session."));
            return false;
        }

        var expectedSig = ComputeSignature(parts[0]);
        byte[] providedSig;
        try
        {
            providedSig = Base64UrlDecode(parts[1]);
        }
        catch (FormatException)
        {
            errorResult = Unauthorized(ApiResponse<object>.Fail("ADMIN_INVALID_TOKEN", "Invalid admin session."));
            return false;
        }

        if (!CryptographicOperations.FixedTimeEquals(expectedSig, providedSig))
        {
            errorResult = Unauthorized(ApiResponse<object>.Fail("ADMIN_INVALID_TOKEN", "Invalid admin session."));
            return false;
        }

        try
        {
            var payloadBytes = Base64UrlDecode(parts[0]);
            var payload = JsonSerializer.Deserialize<AdminTokenPayload>(payloadBytes);
            if (payload is null || DateTimeOffset.UtcNow.ToUnixTimeSeconds() >= payload.Exp)
            {
                errorResult = Unauthorized(ApiResponse<object>.Fail("ADMIN_TOKEN_EXPIRED", "Admin session has expired. Please log in again."));
                return false;
            }
        }
        catch
        {
            errorResult = Unauthorized(ApiResponse<object>.Fail("ADMIN_INVALID_TOKEN", "Invalid admin session."));
            return false;
        }

        errorResult = null;
        return true;
    }

    private byte[] ComputeSignature(string payloadPart)
    {
        var secret = _configuration["Admin:SigningSecret"]
            ?? _configuration["GuestSession:SigningSecret"]
            ?? "TalkHub-Fallback-Admin-Secret";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(payloadPart));
    }

    private static bool FixedTimeEquals(string expected, string provided) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(provided));

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string input)
    {
        var padded = input.Replace('-', '+').Replace('_', '/');
        switch (padded.Length % 4)
        {
            case 2: padded += "=="; break;
            case 3: padded += "="; break;
        }
        return Convert.FromBase64String(padded);
    }
}
