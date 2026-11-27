using System.Net;
using System.Text.Json;
using TalkHub.Application.Common;
using TalkHub.Domain.Exceptions;

namespace TalkHub.API.Middleware;

public sealed class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (DomainException ex)
        {
            _logger.LogWarning("Domain rule violation {Code}: {Message}", ex.Code, ex.Message);
            var statusCode = MapStatusCode(ex.Code);
            await WriteErrorAsync(context, statusCode, ex.Code, ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception while processing {Method} {Path}", context.Request.Method, context.Request.Path);
            await WriteErrorAsync(context, HttpStatusCode.InternalServerError, "INTERNAL_ERROR", "An unexpected error occurred.");
        }
    }

    private static HttpStatusCode MapStatusCode(string code) => code switch
    {
        "ROOM_NOT_FOUND" or "GUEST_NOT_FOUND" or "NO_AVAILABLE_ROOMS" => HttpStatusCode.NotFound,
        "UNAUTHORIZED_ROOM_CLOSE" or "INVALID_ROOM_PASSWORD" => HttpStatusCode.Forbidden,
        "ROOM_FULL" or "ROOM_CLOSED" or "ROOM_EXPIRED" or "ALREADY_IN_ANOTHER_ROOM" => HttpStatusCode.Conflict,
        "INVALID_GUEST_SESSION" or "GUEST_SESSION_EXPIRED" => HttpStatusCode.Unauthorized,
        _ => HttpStatusCode.BadRequest
    };

    private static async Task WriteErrorAsync(HttpContext context, HttpStatusCode statusCode, string code, string message)
    {
        context.Response.StatusCode = (int)statusCode;
        context.Response.ContentType = "application/json";
        var payload = ApiResponse<object>.Fail(code, message);
        await context.Response.WriteAsync(JsonSerializer.Serialize(payload, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        }));
    }
}
