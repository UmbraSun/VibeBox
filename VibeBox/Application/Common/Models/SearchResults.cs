namespace Application.Common.Models;

/// <summary>
/// A message matching a search, with enough context to name and open its channel or conversation.
/// For a direct conversation, <see cref="ConversationName"/> is the other member's display name.
/// </summary>
public sealed record MessageSearchResult(
    Guid MessageId,
    string? Content,
    Guid SenderId,
    string SenderDisplayName,
    Guid? SenderAvatarId,
    DateTime CreatedAtUtc,
    Guid? SpaceId,
    string? SpaceName,
    Guid? ChannelId,
    string? ChannelName,
    Guid? ConversationId,
    string? ConversationName);

public sealed record SpaceSearchResult(
    Guid Id,
    string Name);

public sealed record ChannelSearchResult(
    Guid Id,
    string Name,
    string Type,
    Guid SpaceId,
    string SpaceName);
