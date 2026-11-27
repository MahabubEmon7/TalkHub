using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TalkHub.Domain.Entities;

namespace TalkHub.Infrastructure.Persistence.Configurations;

public sealed class RoomParticipantConfiguration : IEntityTypeConfiguration<RoomParticipant>
{
    public void Configure(EntityTypeBuilder<RoomParticipant> builder)
    {
        builder.ToTable("room_participants");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.Id)
            .HasColumnName("id");

        builder.Property(p => p.RoomId)
            .HasColumnName("room_id")
            .IsRequired();

        builder.Property(p => p.GuestUserId)
            .HasColumnName("guest_user_id")
            .IsRequired();

        builder.Property(p => p.RealtimeKitParticipantId)
            .HasColumnName("realtime_kit_participant_id")
            .HasMaxLength(128);

        builder.Property(p => p.JoinedAt)
            .HasColumnName("joined_at")
            .IsRequired();

        builder.Property(p => p.LeftAt)
            .HasColumnName("left_at");

        builder.Property(p => p.IsMuted)
            .HasColumnName("is_muted")
            .IsRequired();

        builder.Property(p => p.ConnectionStatus)
            .HasColumnName("connection_status")
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.HasOne(p => p.Room)
            .WithMany(r => r.Participants)
            .HasForeignKey(p => p.RoomId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(p => p.GuestUser)
            .WithMany()
            .HasForeignKey(p => p.GuestUserId)
            .OnDelete(DeleteBehavior.Restrict);

        // Enforce at most one active participation row per guest per room
        builder.HasIndex(p => new { p.RoomId, p.GuestUserId })
            .HasFilter("left_at IS NULL")
            .IsUnique()
            .HasDatabaseName("ix_room_participants_active_unique");

        builder.HasIndex(p => new { p.RoomId, p.LeftAt })
            .HasDatabaseName("ix_room_participants_room_active");
    }
}
