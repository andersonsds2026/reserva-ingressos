using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketReservation.Domain.Entities;

namespace TicketReservation.Infrastructure.Persistence.Configurations;

internal sealed class ReservationConfiguration : IEntityTypeConfiguration<Reservation>
{
    public void Configure(EntityTypeBuilder<Reservation> builder)
    {
        builder.ToTable("reservations");

        builder.HasKey(r => r.Id);

        builder.Property(r => r.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(r => r.EventId)
            .HasColumnName("event_id")
            .IsRequired();

        builder.Property(r => r.SeatId)
            .HasColumnName("seat_id")
            .IsRequired();

        builder.Property(r => r.CustomerEmail)
            .HasColumnName("customer_email")
            .HasMaxLength(320)
            .IsRequired();

        builder.Property(r => r.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsConcurrencyToken()
            .IsRequired();

        builder.Property(r => r.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(r => r.ExpiresAt)
            .HasColumnName("expires_at")
            .IsRequired();

        builder.Property(r => r.ConfirmedAt)
            .HasColumnName("confirmed_at");

        builder.Property(r => r.CancelledAt)
            .HasColumnName("cancelled_at");

        builder.HasOne<Event>()
            .WithMany()
            .HasForeignKey(r => r.EventId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Seat>()
            .WithMany()
            .HasForeignKey(r => r.SeatId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(r => r.Ticket)
            .WithOne()
            .HasForeignKey<Ticket>(t => t.ReservationId)
            .OnDelete(DeleteBehavior.Cascade);

        // Invariante no banco (ADR-0001): no máximo uma reserva ativa (Pending ou Confirmed) por assento
        builder.HasIndex(r => r.SeatId)
            .HasDatabaseName("ux_reservations_active_seat")
            .IsUnique()
            .HasFilter("status IN ('Pending', 'Confirmed')");

        // Índice de apoio para o worker de expiração
        builder.HasIndex(r => r.ExpiresAt)
            .HasDatabaseName("ix_reservations_pending_expires_at")
            .HasFilter("status = 'Pending'");
    }
}
