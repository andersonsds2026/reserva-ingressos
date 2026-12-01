namespace TicketReservation.Domain.Interfaces;

/// <summary>
/// Abstração de relógio para inverter a dependência do tempo no domínio (SOLID),
/// permitindo testes determinísticos de expiração sem aguardar tempo real.
/// </summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
