using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Yamb.Application.Interfaces;
using Yamb.Domain.Events;

namespace Yamb.Infrastructure.Telemetry;

/// <summary>
/// Appends domain events to a local JSONL log. Events are published after a
/// successful save, then cleared from the aggregate.
/// </summary>
public sealed class JsonFileDomainEventPublisher : IDomainEventPublisher
{
    private readonly JsonlEventLog _log;

    public JsonFileDomainEventPublisher(
        string? path = null,
        ILogger<JsonFileDomainEventPublisher>? logger = null)
    {
        ILogger effective = logger ?? NullLogger<JsonFileDomainEventPublisher>.Instance;
        _log = new JsonlEventLog(
            path ?? Path.Combine(InfrastructureDataPaths.DataDirectory, "domain-events.jsonl"),
            logger: effective);
    }

    public async Task PublishAsync(
        IReadOnlyList<IDomainEvent> events,
        CancellationToken cancellationToken = default)
    {
        foreach (var domainEvent in events)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await _log.AppendAsync(new
            {
                Type = domainEvent.GetType().Name,
                Event = (object)domainEvent,
                RecordedAtUtc = DateTime.UtcNow
            }, cancellationToken);
        }
    }
}
