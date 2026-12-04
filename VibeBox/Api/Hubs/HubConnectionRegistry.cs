using System.Collections.Concurrent;

namespace Api.Hubs;

/// <summary>
/// Tracks the open <see cref="MessageHub"/> connections of each user, so that their connections can be
/// removed from groups they lose access to. In-memory: valid for a single API instance.
/// </summary>
public sealed class HubConnectionRegistry
{
    // Per-user sets are never removed, which keeps Add/Remove race-free; one small entry per user is negligible.
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, byte>> _connections = new();

    public void Add(Guid userId, string connectionId)
    {
        _connections
            .GetOrAdd(userId, _ => new ConcurrentDictionary<string, byte>())
            .TryAdd(connectionId, 0);
    }

    public void Remove(Guid userId, string connectionId)
    {
        if (_connections.TryGetValue(userId, out var connectionIds))
            connectionIds.TryRemove(connectionId, out _);
    }

    public IReadOnlyCollection<string> GetConnectionIds(Guid userId)
    {
        return _connections.TryGetValue(userId, out var connectionIds)
            ? connectionIds.Keys.ToArray()
            : [];
    }
}
