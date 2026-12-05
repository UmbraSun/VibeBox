using Microsoft.AspNetCore.SignalR;
using StackExchange.Redis;

namespace Api.Hubs;

/// <summary>
/// Events published while Redis is unreachable are lost (SCALING.md, D12), yet hub clients stay connected
/// and would not catch up until their next reconnect. When the Redis subscription connection is restored,
/// each instance asks its own clients to resynchronize, which they do as after a reconnect.
/// </summary>
public sealed class HubResyncOnRedisRestore : IHostedService
{
    public const string ResyncRequiredEvent = "ResyncRequired";

    // Lets the backplane resubscribe to its channels first, so events after the catch-up arrive.
    private static readonly TimeSpan ResubscribeGrace = TimeSpan.FromSeconds(1);

    private readonly IConnectionMultiplexer _redis;
    private readonly IHubContext<MessageHub> _messageHub;
    private readonly HubConnectionRegistry _connectionRegistry;
    private readonly ILogger<HubResyncOnRedisRestore> _logger;

    public HubResyncOnRedisRestore(
        IConnectionMultiplexer redis,
        IHubContext<MessageHub> messageHub,
        HubConnectionRegistry connectionRegistry,
        ILogger<HubResyncOnRedisRestore> logger)
    {
        _redis = redis;
        _messageHub = messageHub;
        _connectionRegistry = connectionRegistry;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _redis.ConnectionRestored += OnConnectionRestored;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _redis.ConnectionRestored -= OnConnectionRestored;
        return Task.CompletedTask;
    }

    private void OnConnectionRestored(object? sender, ConnectionFailedEventArgs args)
    {
        if (args.ConnectionType == ConnectionType.Subscription)
            _ = RequestResyncAsync();
    }

    private async Task RequestResyncAsync()
    {
        try
        {
            await Task.Delay(ResubscribeGrace);

            var connectionIds = _connectionRegistry.GetAllConnectionIds();
            _logger.LogWarning(
                "Redis connection restored; asking {ConnectionCount} hub connections to resynchronize.",
                connectionIds.Count);

            await _messageHub.Clients.Clients(connectionIds).SendAsync(ResyncRequiredEvent);
        }
        catch (Exception exception) when (exception is RedisException or IOException or HubException)
        {
            // Clients still catch up on their next reconnect.
            _logger.LogError(exception, "Could not ask hub connections to resynchronize.");
        }
    }
}
