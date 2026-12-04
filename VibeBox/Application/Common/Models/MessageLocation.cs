namespace Application.Common.Models;

/// <summary>Where a message lives: exactly one of a channel or a conversation.</summary>
public sealed record MessageLocation(Guid? ChannelId, Guid? ConversationId)
{
    public static MessageLocation Channel(Guid channelId) => new(channelId, null);

    public static MessageLocation Conversation(Guid conversationId) => new(null, conversationId);
}
