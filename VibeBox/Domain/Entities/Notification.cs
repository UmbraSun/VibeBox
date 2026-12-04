using Domain.Enums;

namespace Domain.Entities;

/// <summary>
/// A notification addressed to one user about an action performed by another user (the actor).
/// </summary>
public sealed class Notification
{
    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public NotificationType Type { get; private set; }

    public Guid ActorId { get; private set; }

    public Guid? SpaceId { get; private set; }

    public Guid? ChannelId { get; private set; }

    public Guid? ConversationId { get; private set; }

    public Guid? MessageId { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime? ReadAtUtc { get; private set; }

    public User User { get; private set; } = null!;

    public User Actor { get; private set; } = null!;

    public Space? Space { get; private set; }

    public Channel? Channel { get; private set; }

    public Conversation? Conversation { get; private set; }

    public Message? Message { get; private set; }

    private Notification() { }

    /// <summary>
    /// Creates a mention or reply notification. <paramref name="spaceId"/> is required for channel messages.
    /// </summary>
    public static Notification ForMessage(
        Guid userId,
        NotificationType type,
        Message message,
        Guid? spaceId,
        DateTime createdAtUtc)
    {
        if (type is not (NotificationType.Mention or NotificationType.Reply))
            throw new ArgumentOutOfRangeException(nameof(type), type, "Not a message notification type.");

        if (message.ChannelId.HasValue != spaceId.HasValue)
            throw new ArgumentException("A space is required exactly for channel messages.", nameof(spaceId));

        return new Notification
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Type = type,
            ActorId = message.SenderId,
            SpaceId = spaceId,
            ChannelId = message.ChannelId,
            ConversationId = message.ConversationId,
            MessageId = message.Id,
            CreatedAtUtc = createdAtUtc
        };
    }

    public static Notification AddedToSpace(
        Guid userId,
        Guid actorId,
        Guid spaceId,
        DateTime createdAtUtc)
    {
        return new Notification
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Type = NotificationType.AddedToSpace,
            ActorId = actorId,
            SpaceId = spaceId,
            CreatedAtUtc = createdAtUtc
        };
    }

    public static Notification AddedToConversation(
        Guid userId,
        Guid actorId,
        Guid conversationId,
        DateTime createdAtUtc)
    {
        return new Notification
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Type = NotificationType.AddedToConversation,
            ActorId = actorId,
            ConversationId = conversationId,
            CreatedAtUtc = createdAtUtc
        };
    }
}
