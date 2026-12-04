using Api.Hubs;
using Application.Common.Interfaces;
using Microsoft.AspNetCore.SignalR;

namespace Api.Services;

public sealed class SignalRNotificationPublisher : IUserNotificationPublisher
{
    private readonly IHubContext<MessageHub> _messageHub;
    private readonly ILogger<SignalRNotificationPublisher> _logger;

    public SignalRNotificationPublisher(
        IHubContext<MessageHub> messageHub,
        ILogger<SignalRNotificationPublisher> logger)
    {
        _messageHub = messageHub;
        _logger = logger;
    }

    public async Task PublishChangedAsync(
        IEnumerable<Guid> userIds,
        CancellationToken cancellationToken)
    {
        var groups = userIds
            .Distinct()
            .Select(MessageHub.GetUserGroupName)
            .ToList();

        if (groups.Count == 0)
            return;

        try
        {
            await _messageHub.Clients
                .Groups(groups)
                .SendAsync("NotificationsChanged", cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Notifications are already persisted and clients reload them on reconnect,
            // so a failed push must not fail the request that created them.
            _logger.LogWarning(
                exception,
                "Failed to push notification changes to {RecipientCount} users.",
                groups.Count);
        }
    }
}
