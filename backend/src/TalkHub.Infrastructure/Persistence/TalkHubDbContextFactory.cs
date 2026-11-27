using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace TalkHub.Infrastructure.Persistence;

public sealed class TalkHubDbContextFactory : IDesignTimeDbContextFactory<TalkHubDbContext>
{
    public TalkHubDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<TalkHubDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("TALKHUB_CONNECTION_STRING")
            ?? "Host=localhost;Port=5432;Database=talkhub;Username=postgres;Password=postgres";

        optionsBuilder.UseNpgsql(connectionString);
        return new TalkHubDbContext(optionsBuilder.Options);
    }
}
