using Api.Hubs;
using Application.Common.Interfaces;
using Application.Common.Models;
using Microsoft.AspNetCore.SignalR;

namespace Api.Services;

/// <summary>
/// Sends message and conversation events over the message hub. Channel events carry a <c>channelId</c>,
/// conversation events a <c>conversationId</c>; conversation message changes also refresh the members' conversation lists.
/// </summary>
public sealed class SignalRRealtimeEventPublisher : IRealtimeEventPublisher
{
    private readonly IHubContext<MessageHub> _messageHub;
    private readonly MessageHubGroupEvictor _groupEvictor;
    private readonly IConversationRepository _conversationRepository;
    private readonly ILogger<SignalRRealtimeEventPublisher> _logger;

    public SignalRRealtimeEventPublisher(
        IHubContext<MessageHub> messageHub,
        MessageHubGroupEvictor groupEvictor,
        IConversationRepository conversationRepository,
        ILogger<SignalRRealtimeEventPublisher> logger)
    {
        _messageHub = messageHub;
        _groupEvictor = groupEvictor;
        _conversationRepository = conversationRepository;
        _logger = logger;
    }

    public async Task MessageCreatedAsync(
        MessageLocation location,
        MessageResponse message,
        CancellationToken cancellationToken)
    {
        object payload = location.ConversationId is { } conversationId
            ? new { message.Id, ConversationId = conversationId, Message = message }
            : new { message.Id, location.ChannelId, Message = message };

        await SendToLocationAsync(location, "MessageCreated", payload, cancellationToken);
    }

    public async Task MessageUpdatedAsync(
        MessageLocation location,
        EditedMessageResponse message,
        CancellationToken cancellationToken)
    {
        object payload = location.ConversationId is { } conversationId
            ? new { message.Id, ConversationId = conversationId, message.Content, message.UpdatedAtUtc }
            : new { message.Id, location.ChannelId, message.Content, message.UpdatedAtUtc };

        // The conversation list shows the last message preview, which may be the edited one.
        await SendToLocationAsync(location, "MessageUpdated", payload, cancellationToken);
    }

    public async Task MessageDeletedAsync(
        MessageLocation location,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        object payload = location.ConversationId is { } conversationId
            ? new { Id = messageId, ConversationId = conversationId }
            : new { Id = messageId, location.ChannelId };

        await SendToLocationAsync(location, "MessageDeleted", payload, cancellationToken);
    }

    public Task MessageReactionChangedAsync(
        MessageLocation location,
        Guid messageId,
        string emoji,
        Guid userId,
        bool added,
        int count,
        CancellationToken cancellationToken)
    {
        object payload = location.ConversationId is { } conversationId
            ? new { MessageId = messageId, ConversationId = conversationId, Emoji = emoji, UserId = userId, Added = added, Count = count }
            : new { MessageId = messageId, location.ChannelId, Emoji = emoji, UserId = userId, Added = added, Count = count };

        // Reactions do not change the conversation list, so members' lists are not refreshed.
        return SendAsync([GetLocationGroupName(location)], "MessageReactionChanged", payload, cancellationToken);
    }

    public async Task ConversationUpdatedAsync(
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var memberIds = await _conversationRepository.GetMemberIdsAsync(
            conversationId,
            cancellationToken);

        await SendConversationUpdatedAsync(memberIds, conversationId, cancellationToken);
    }

    public async Task ConversationMemberRemovedAsync(
        Guid conversationId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        await _groupEvictor.EvictFromConversationAsync(userId, conversationId, cancellationToken);
        await ConversationUpdatedAsync(conversationId, cancellationToken);

        // The removed user is no longer a member, so they are told separately to drop the conversation.
        await SendConversationUpdatedAsync([userId], conversationId, cancellationToken);
    }

    public Task SpaceMemberRemovedAsync(
        Guid spaceId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        return _groupEvictor.EvictFromSpaceAsync(userId, spaceId, cancellationToken);
    }

    private async Task SendToLocationAsync(
        MessageLocation location,
        string eventName,
        object payload,
        CancellationToken cancellationToken)
    {
        await SendAsync([GetLocationGroupName(location)], eventName, payload, cancellationToken);

        if (location.ConversationId is { } conversationId)
            await ConversationUpdatedAsync(conversationId, cancellationToken);
    }

    private Task SendConversationUpdatedAsync(
        IEnumerable<Guid> userIds,
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        return SendAsync(
            userIds.Select(MessageHub.GetUserGroupName).ToList(),
            "ConversationUpdated",
            new { ConversationId = conversationId },
            cancellationToken);
    }

    private async Task SendAsync(
        IReadOnlyList<string> groups,
        string eventName,
        object payload,
        CancellationToken cancellationToken)
    {
        if (groups.Count == 0)
            return;

        try
        {
            await _messageHub.Clients
                .Groups(groups)
                .SendAsync(eventName, payload, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The change is already saved and clients reload state on reconnect,
            // so a failed push must not fail the request that made it.
            _logger.LogWarning(exception, "Failed to send {EventName} to {GroupCount} groups.", eventName, groups.Count);
        }
    }

    private static string GetLocationGroupName(MessageLocation location)
    {
        return location.ConversationId is { } conversationId
            ? MessageHub.GetConversationGroupName(conversationId)
            : MessageHub.GetChannelGroupName(location.ChannelId!.Value);
    }
}
