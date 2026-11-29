using Yamb.Domain.Events;

namespace Yamb.Application.Interfaces;

/// <summary>
/// Publishes domain events raised while handling a command. Implementations
/// live in Infrastructure so the domain stays free of I/O concerns.
/// </summary>
public interface IDomainEventPublisher
{
    Task PublishAsync(IReadOnlyList<IDomainEvent> events, CancellationToken cancellationToken = default);
}
