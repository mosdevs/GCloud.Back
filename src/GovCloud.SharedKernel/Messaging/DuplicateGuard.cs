using System.Collections.Concurrent;

namespace GovCloud.SharedKernel.Messaging;

/// <summary>
/// Process-local duplicate filter for consumers. Durable inbox is deferred to later stages.
/// </summary>
public sealed class DuplicateGuard
{
    private readonly ConcurrentDictionary<Guid, byte> _seen = new();

    public bool TryAccept(Guid messageId) => _seen.TryAdd(messageId, 0);
}
