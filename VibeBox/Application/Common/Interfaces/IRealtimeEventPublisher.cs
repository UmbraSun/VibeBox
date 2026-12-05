using Application.Common.Models;

namespace Application.Common.Interfaces;

/// <summary>
/// Pushes message and membership changes to connected clients. Call only after the changes have been saved.
/// Delivery is best effort: the state is persisted and clients reload it on reconnect.
/// </summary>
public interface IRealtimeEventPublisher
{
    Task MessageCreatedAsync(
        MessageLocation location,
        MessageResponse message,
        CancellationToken cancellationToken);

    Task MessageUpdatedAsync(
        MessageLocation location,
        EditedMessageResponse message,
        CancellationToken cancellationToken);

    Task MessageDeletedAsync(
        MessageLocation location,
        Guid messageId,
        CancellationToken cancellationToken);

    Task MessageReactionChangedAsync(
        MessageLocation location,
        Guid messageId,
        string emoji,
        Guid userId,
        bool added,
        int count,
        CancellationToken cancellationToken);

    /// <summary>Tells the conversation's current members to refresh it (name, members, last message, unread count).</summary>
    Task ConversationUpdatedAsync(
        Guid conversationId,
        CancellationToken cancellationToken);

    /// <summary>Stops the user's connections from receiving the conversation's events and tells everyone involved.</summary>
    Task ConversationMemberRemovedAsync(
        Guid conversationId,
        Guid userId,
        CancellationToken cancellationToken);

    /// <summary>Stops the user's connections from receiving events of the space's channels.</summary>
    Task SpaceMemberRemovedAsync(
        Guid spaceId,
        Guid userId,
        CancellationToken cancellationToken);
}
