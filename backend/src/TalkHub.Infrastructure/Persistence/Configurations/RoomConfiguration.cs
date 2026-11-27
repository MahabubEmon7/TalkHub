using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TalkHub.Domain.Entities;

namespace TalkHub.Infrastructure.Persistence.Configurations;

public sealed class RoomConfiguration : IEntityTypeConfiguration<Room>
{
    public void Configure(EntityTypeBuilder<Room> builder)
    {
        builder.ToTable("rooms");

        builder.HasKey(r => r.Id);

        builder.Property(r => r.Id)
            .HasColumnName("id");

        builder.Property(r => r.RoomCode)
            .HasColumnName("room_code")
            .HasMaxLength(16)
            .IsRequired();

        builder.Property(r => r.Name)
            .HasColumnName("name")
            .HasMaxLength(80)
            .IsRequired();

        builder.Property(r => r.Description)
            .HasColumnName("description")
            .HasMaxLength(500)
            .IsRequired();

        builder.Property(r => r.CreatedByGuestId)
            .HasColumnName("created_by_guest_id")
            .IsRequired();

        builder.Property(r => r.MaxParticipants)
            .HasColumnName("max_participants")
            .IsRequired();

        builder.Property(r => r.RoomType)
            .HasColumnName("room_type")
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();

        builder.Property(r => r.PasswordHash)
            .HasColumnName("password_hash")
            .HasMaxLength(256);

        builder.Property(r => r.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();

        builder.Property(r => r.RealtimeKitMeetingId)
            .HasColumnName("realtime_kit_meeting_id")
            .HasMaxLength(128);

        builder.Property(r => r.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(r => r.ExpiresAt)
            .HasColumnName("expires_at")
            .IsRequired();

        builder.HasOne(r => r.CreatedByGuest)
            .WithMany()
            .HasForeignKey(r => r.CreatedByGuestId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(r => r.Participants)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(r => r.RoomCode)
            .IsUnique()
            .HasDatabaseName("ix_rooms_room_code");

        builder.HasIndex(r => new { r.RoomType, r.Status, r.ExpiresAt })
            .HasDatabaseName("ix_rooms_discovery");
    }
}
