using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TalkHub.Application.Interfaces;
using TalkHub.Application.Services;
using TalkHub.Infrastructure.Persistence;
using TalkHub.Infrastructure.Persistence.Repositories;
using TalkHub.Infrastructure.RealtimeKit;
using TalkHub.Infrastructure.Security;

namespace TalkHub.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Host=localhost;Port=5432;Database=talkhub;Username=postgres;Password=postgres";

        services.AddDbContext<TalkHubDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsAssembly(typeof(TalkHubDbContext).Assembly.FullName)));

        services.Configure<GuestSessionOptions>(options =>
        {
            var section = configuration.GetSection(GuestSessionOptions.SectionName);
            if (!string.IsNullOrWhiteSpace(section["SigningSecret"]))
            {
                options.SigningSecret = section["SigningSecret"]!;
            }
            if (int.TryParse(section["ExpirationHours"], out var hours))
            {
                options.ExpirationHours = hours;
            }
        });

        services.AddScoped<IGuestUserRepository, GuestUserRepository>();
        services.AddScoped<IRoomRepository, RoomRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<IGuestSessionTokenService, HmacGuestSessionTokenService>();

        services.Configure<CloudflareRealtimeKitOptions>(options =>
        {
            var section = configuration.GetSection(CloudflareRealtimeKitOptions.SectionName);
            if (!string.IsNullOrWhiteSpace(section["BaseUrl"])) options.BaseUrl = section["BaseUrl"]!;
            if (!string.IsNullOrWhiteSpace(section["AccountId"])) options.AccountId = section["AccountId"]!;
            if (!string.IsNullOrWhiteSpace(section["AppId"])) options.AppId = section["AppId"]!;
            if (!string.IsNullOrWhiteSpace(section["ApiToken"])) options.ApiToken = section["ApiToken"]!;
            if (!string.IsNullOrWhiteSpace(section["HostPresetName"])) options.HostPresetName = section["HostPresetName"]!;
            if (!string.IsNullOrWhiteSpace(section["ParticipantPresetName"])) options.ParticipantPresetName = section["ParticipantPresetName"]!;
            if (int.TryParse(section["TokenExpirationMinutes"], out var mins)) options.TokenExpirationMinutes = mins;
        });

        services.AddHttpClient<IRealtimeKitService, CloudflareRealtimeKitService>();

        services.AddScoped<IGuestSessionService, GuestSessionService>();
        services.AddScoped<IRoomService, RoomService>();

        return services;
    }
}
