using Application.Common.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Api.Hubs;

/// <summary>
/// Realtime events for messages and conversations. A client keeps one connection per tab and states
/// everything it wants to receive in one <see cref="Subscribe"/> call, repeated after each reconnect.
/// Each connection is also in its user's group for user-level events.
/// </summary>
[Authorize]
public sealed class MessageHub : Hub
{
    /// <summary>Limits connections per user (tabs and devices), so one account cannot exhaust the server.</summary>
    public const int MaxConnectionsPerUser = 20;

    /// <summary>Upper bound for one subscription call; a client with more chats subscribes to the open ones.</summary>
    public const int MaxSubscriptionIds = 500;

    private readonly ISpaceRepository _spaceRepository;
    private readonly IConversationRepository _conversationRepository;
    private readonly HubConnectionRegistry _connectionRegistry;
    private readonly ILogger<MessageHub> _logger;

    public MessageHub(
        ISpaceRepository spaceRepository,
        IConversationRepository conversationRepository,
        HubConnectionRegistry connectionRegistry,
        ILogger<MessageHub> logger)
    {
        _spaceRepository = spaceRepository;
        _conversationRepository = conversationRepository;
        _connectionRegistry = connectionRegistry;
        _logger = logger;
    }

    /// <summary>
    /// Joins the groups of the given channels and conversations the user may access; returns the ids that
    /// were refused (not found, no longer a member, or not a text channel), so the client can stop asking.
    /// </summary>
    public async Task<SubscriptionResult> Subscribe(Guid[] channelIds, Guid[] conversationIds)
    {
        if (channelIds.Length + conversationIds.Length > MaxSubscriptionIds)
            throw new HubException($"At most {MaxSubscriptionIds} channels and conversations can be subscribed at once.");

        var userId = GetUserId();
        var cancellationToken = Context.ConnectionAborted;

        var allowedChannels = channelIds.Length == 0
            ? []
            : await _spaceRepository.GetAccessibleTextChannelIdsAsync(userId, channelIds, cancellationToken);

        var allowedConversations = conversationIds.Length == 0
            ? []
            : await _conversationRepository.GetMemberConversationIdsAsync(userId, conversationIds, cancellationToken);

        foreach (var channelId in allowedChannels)
            await Groups.AddToGroupAsync(Context.ConnectionId, GetChannelGroupName(channelId), cancellationToken);

        foreach (var conversationId in allowedConversations)
            await Groups.AddToGroupAsync(Context.ConnectionId, GetConversationGroupName(conversationId), cancellationToken);

        return new SubscriptionResult(
            channelIds.Except(allowedChannels).ToArray(),
            conversationIds.Except(allowedConversations).ToArray());
    }

    public async Task Unsubscribe(Guid[] channelIds, Guid[] conversationIds)
    {
        var cancellationToken = Context.ConnectionAborted;

        foreach (var channelId in channelIds)
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, GetChannelGroupName(channelId), cancellationToken);

        foreach (var conversationId in conversationIds)
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, GetConversationGroupName(conversationId), cancellationToken);
    }

    public override async Task OnConnectedAsync()
    {
        var userId = GetUserId();

        if (_connectionRegistry.GetConnectionIds(userId).Count >= MaxConnectionsPerUser)
        {
            _logger.LogWarning("User {UserId} exceeded {Limit} hub connections; connection refused.", userId, MaxConnectionsPerUser);
            Context.Abort();
            return;
        }

        _connectionRegistry.Add(userId, Context.ConnectionId);

        await Groups.AddToGroupAsync(
            Context.ConnectionId,
            GetUserGroupName(userId),
            Context.ConnectionAborted);

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        _connectionRegistry.Remove(GetUserId(), Context.ConnectionId);

        await base.OnDisconnectedAsync(exception);
    }

    public static string GetChannelGroupName(Guid channelId)
        => $"channel:{channelId}";

    public static string GetConversationGroupName(Guid conversationId)
        => $"conversation:{conversationId}";

    public static string GetUserGroupName(Guid userId)
        => $"user:{userId}";

    private Guid GetUserId()
    {
        if (Guid.TryParse(Context.UserIdentifier, out var userId))
            return userId;

        throw new HubException("Authenticated user ID is unavailable.");
    }
}

public sealed record SubscriptionResult(
    Guid[] RejectedChannelIds,
    Guid[] RejectedConversationIds);
