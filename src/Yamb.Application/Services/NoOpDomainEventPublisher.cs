using Yamb.Application.Interfaces;
using Yamb.Domain.Events;

namespace Yamb.Application.Services;

public sealed class NoOpDomainEventPublisher : IDomainEventPublisher
{
    public static NoOpDomainEventPublisher Instance { get; } = new();

    public Task PublishAsync(
        IReadOnlyList<IDomainEvent> events,
        CancellationToken cancellationToken = default) => Task.CompletedTask;
}
