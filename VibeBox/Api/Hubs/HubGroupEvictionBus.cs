using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using StackExchange.Redis;

namespace Api.Hubs;

/// <summary>
/// Removes a user's hub connections from groups on every API instance (SCALING.md, D12). Each instance
/// knows only its own connections (<see cref="HubConnectionRegistry"/>), so with Redis configured an
/// eviction is published and every instance, this one included, evicts its local connections. Without
/// Redis (a single instance) the eviction is applied directly.
/// </summary>
public sealed class HubGroupEvictionBus
{
    internal static readonly RedisChannel Channel = RedisChannel.Literal("vibebox:hub-evictions");

    private readonly IHubContext<MessageHub> _messageHub;
    private readonly HubConnectionRegistry _connectionRegistry;
    private readonly IConnectionMultiplexer? _redis;
    private readonly ILogger<HubGroupEvictionBus> _logger;

    public HubGroupEvictionBus(
        IHubContext<MessageHub> messageHub,
        HubConnectionRegistry connectionRegistry,
        ILogger<HubGroupEvictionBus> logger,
        IConnectionMultiplexer? redis = null)
    {
        _messageHub = messageHub;
        _connectionRegistry = connectionRegistry;
        _logger = logger;
        _redis = redis;
    }

    public async Task EvictAsync(
        Guid userId,
        IReadOnlyCollection<string> groupNames,
        CancellationToken cancellationToken)
    {
        if (groupNames.Count == 0)
            return;

        var eviction = new HubGroupEviction(userId, groupNames);

        if (_redis is null)
        {
            await EvictLocalConnectionsAsync(eviction, cancellationToken);
            return;
        }

        try
        {
            await _redis.GetSubscriber().PublishAsync(Channel, JsonSerializer.Serialize(eviction));
        }
        catch (RedisException exception)
        {
            // Other instances keep the user's connections in the groups until they reconnect, when
            // Subscribe checks access again; at least this instance's connections are evicted now.
            _logger.LogWarning(exception, "Could not publish the hub group eviction of user {UserId}.", userId);
            await EvictLocalConnectionsAsync(eviction, cancellationToken);
        }
    }

    internal async Task EvictLocalConnectionsAsync(
        HubGroupEviction eviction,
        CancellationToken cancellationToken)
    {
        var connectionIds = _connectionRegistry.GetConnectionIds(eviction.UserId);

        foreach (var groupName in eviction.GroupNames)
        {
            foreach (var connectionId in connectionIds)
            {
                await _messageHub.Groups.RemoveFromGroupAsync(connectionId, groupName, cancellationToken);
            }
        }
    }
}

public sealed record HubGroupEviction(Guid UserId, IReadOnlyCollection<string> GroupNames);

/// <summary>Applies the evictions published by any instance to this instance's connections.</summary>
public sealed class HubGroupEvictionSubscriber : IHostedService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly HubGroupEvictionBus _bus;
    private readonly ILogger<HubGroupEvictionSubscriber> _logger;

    public HubGroupEvictionSubscriber(
        IConnectionMultiplexer redis,
        HubGroupEvictionBus bus,
        ILogger<HubGroupEvictionSubscriber> logger)
    {
        _redis = redis;
        _bus = bus;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken) =>
        _redis.GetSubscriber().SubscribeAsync(HubGroupEvictionBus.Channel, (channel, value) => _ = ApplyAsync(value));

    public Task StopAsync(CancellationToken cancellationToken) =>
        _redis.GetSubscriber().UnsubscribeAsync(HubGroupEvictionBus.Channel);

    private async Task ApplyAsync(RedisValue value)
    {
        try
        {
            var eviction = JsonSerializer.Deserialize<HubGroupEviction>(value.ToString())
                ?? throw new JsonException("Empty hub group eviction.");

            await _bus.EvictLocalConnectionsAsync(eviction, CancellationToken.None);
        }
        catch (Exception exception) when (exception is JsonException or IOException or HubException)
        {
            _logger.LogError(exception, "Could not apply a hub group eviction.");
        }
    }
}
