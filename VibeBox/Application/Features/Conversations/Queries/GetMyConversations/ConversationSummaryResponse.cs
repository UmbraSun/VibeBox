namespace Application.Features.Conversations.Queries.GetMyConversations;

public sealed record ConversationSummaryResponse(
    Guid Id,
    string Type,
    string? Name,
    DateTime CreatedAtUtc,
    DateTime? LastMessageAtUtc,
    Guid? OtherUserId,
    string? OtherUserEmail,
    string? OtherUserDisplayName,
    Guid? OtherUserAvatarId,
    DateTime? LastReadAtUtc,
    string? LastMessageContent,
    DateTime? LastMessageCreatedAtUtc,
    Guid? LastMessageSenderId,
    bool LastMessageHasAttachments,
    int UnreadCount);