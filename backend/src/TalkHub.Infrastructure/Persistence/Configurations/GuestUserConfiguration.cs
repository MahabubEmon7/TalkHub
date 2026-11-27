using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TalkHub.Domain.Entities;

namespace TalkHub.Infrastructure.Persistence.Configurations;

public sealed class GuestUserConfiguration : IEntityTypeConfiguration<GuestUser>
{
    public void Configure(EntityTypeBuilder<GuestUser> builder)
    {
        builder.ToTable("guest_users");

        builder.HasKey(g => g.Id);

        builder.Property(g => g.Id)
            .HasColumnName("id");

        builder.Property(g => g.GuestId)
            .HasColumnName("guest_id")
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(g => g.Nickname)
            .HasColumnName("nickname")
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(g => g.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(g => g.LastActiveAt)
            .HasColumnName("last_active_at")
            .IsRequired();

        builder.HasIndex(g => g.GuestId)
            .IsUnique()
            .HasDatabaseName("ix_guest_users_guest_id");

        builder.HasIndex(g => g.LastActiveAt)
            .HasDatabaseName("ix_guest_users_last_active_at");
    }
}
