using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketReservation.Domain.Entities;

namespace TicketReservation.Infrastructure.Persistence.Configurations;

internal sealed class TicketConfiguration : IEntityTypeConfiguration<Ticket>
{
    public void Configure(EntityTypeBuilder<Ticket> builder)
    {
        builder.ToTable("tickets");

        builder.HasKey(t => t.Id);

        builder.Property(t => t.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(t => t.ReservationId)
            .HasColumnName("reservation_id")
            .IsRequired();

        builder.Property(t => t.EventId)
            .HasColumnName("event_id")
            .IsRequired();

        builder.Property(t => t.SeatId)
            .HasColumnName("seat_id")
            .IsRequired();

        builder.Property(t => t.Code)
            .HasColumnName("code")
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(t => t.IdempotencyKey)
            .HasColumnName("idempotency_key")
            .HasMaxLength(128)
            .IsRequired();

        builder.Property(t => t.IssuedAt)
            .HasColumnName("issued_at")
            .IsRequired();

        builder.HasIndex(t => t.ReservationId)
            .HasDatabaseName("ux_tickets_reservation_id")
            .IsUnique();

        builder.HasIndex(t => new { t.ReservationId, t.IdempotencyKey })
            .HasDatabaseName("ux_tickets_reservation_idempotency")
            .IsUnique();

        builder.HasIndex(t => t.Code)
            .HasDatabaseName("ux_tickets_code")
            .IsUnique();
    }
}
