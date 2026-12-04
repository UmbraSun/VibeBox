using Domain.Enums;

namespace Application.Common.Models;

public sealed record NotificationResponse(
    Guid Id,
    NotificationType Type,
    Guid ActorId,
    string ActorEmail,
    string ActorDisplayName,
    Guid? SpaceId,
    string? SpaceName,
    Guid? ChannelId,
    string? ChannelName,
    Guid? ConversationId,
    string? ConversationName,
    Guid? MessageId,
    string? MessagePreview,
    DateTime CreatedAtUtc,
    DateTime? ReadAtUtc);
