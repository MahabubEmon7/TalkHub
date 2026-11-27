using Microsoft.EntityFrameworkCore;
using TalkHub.Domain.Entities;

namespace TalkHub.Infrastructure.Persistence;

public sealed class TalkHubDbContext : DbContext
{
    public DbSet<GuestUser> GuestUsers => Set<GuestUser>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<RoomParticipant> RoomParticipants => Set<RoomParticipant>();
    public DbSet<AdminCredential> AdminCredentials => Set<AdminCredential>();

    public TalkHubDbContext(DbContextOptions<TalkHubDbContext> options) : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TalkHubDbContext).Assembly);
    }
}
