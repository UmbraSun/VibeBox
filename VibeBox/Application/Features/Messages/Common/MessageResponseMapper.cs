using Application.Common.Interfaces;
using Application.Common.Models;
using Domain.Entities;

namespace Application.Features.Messages.Common;

/// <summary>
/// Builds <see cref="MessageResponse"/> from a message loaded with its sender,
/// attachments and reply target (including the reply target's sender).
/// </summary>
public static class MessageResponseMapper
{
    public static IReadOnlyDictionary<Guid, IReadOnlyList<MessageReactionResponse>> GroupReactions(
        IEnumerable<MessageReaction> reactions,
        Guid currentUserId)
    {
        return reactions
            .GroupBy(reaction => reaction.MessageId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<MessageReactionResponse>)group
                    .GroupBy(reaction => reaction.Emoji)
                    .Select(emojiGroup => new MessageReactionResponse(
                        emojiGroup.Key,
                        emojiGroup.Count(),
                        emojiGroup.Any(reaction => reaction.UserId == currentUserId)))
                    .ToList());
    }

    public static IReadOnlyList<MessageResponse> ToResponses(
        IEnumerable<Message> messages,
        IReadOnlyDictionary<Guid, IReadOnlyList<MessageReactionResponse>> reactionsByMessage)
    {
        return messages
            .Select(message => ToResponse(
                message,
                reactionsByMessage.TryGetValue(message.Id, out var reactions)
                    ? reactions
                    : Array.Empty<MessageReactionResponse>()))
            .ToList();
    }

    /// <summary>Loads a message that was just saved and maps it; a new message has no reactions yet.</summary>
    public static async Task<MessageResponse> LoadNewMessageAsync(
        IMessageRepository messageRepository,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        var message = await messageRepository.GetByIdWithDetailsAsync(messageId, cancellationToken)
            ?? throw new InvalidOperationException($"Message {messageId} was not found after saving.");

        return ToResponse(message, Array.Empty<MessageReactionResponse>());
    }

    public static MessageResponse ToResponse(
        Message message,
        IReadOnlyList<MessageReactionResponse> reactions)
    {
        return new MessageResponse(
            message.Id,
            message.ChannelId,
            message.SenderId,
            message.Sender.Email,
            message.Sender.DisplayName,
            message.Sender.AvatarId,
            message.Content,
            message.CreatedAtUtc,
            message.UpdatedAtUtc,
            message.Attachments
                .Select(attachment => new MessageAttachmentResponse(
                    attachment.Id,
                    attachment.FileName,
                    attachment.ContentType,
                    attachment.SizeBytes))
                .ToList(),
            message.ReplyToMessageId,
            message.ReplyToMessage is null
                ? null
                : new MessageReplyResponse(
                    message.ReplyToMessage.Id,
                    message.ReplyToMessage.SenderId,
                    message.ReplyToMessage.Sender.Email,
                    message.ReplyToMessage.Sender.DisplayName,
                    message.ReplyToMessage.Content),
            reactions);
    }
}
