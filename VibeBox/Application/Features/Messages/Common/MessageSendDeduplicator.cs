using Application.Common.Exceptions;
using Application.Common.Interfaces;
using Application.Common.Models;

namespace Application.Features.Messages.Common;

/// <summary>
/// Makes sending a message safe to retry: a send that carries a client message id the sender already
/// used returns the stored message instead of creating a second one.
/// </summary>
public sealed class MessageSendDeduplicator
{
    private readonly IMessageRepository _messageRepository;
    private readonly IMessageReactionRepository _reactionRepository;
    private readonly ICurrentUserService _currentUserService;

    public MessageSendDeduplicator(
        IMessageRepository messageRepository,
        IMessageReactionRepository reactionRepository,
        ICurrentUserService currentUserService)
    {
        _messageRepository = messageRepository;
        _reactionRepository = reactionRepository;
        _currentUserService = currentUserService;
    }

    /// <summary>
    /// Returns the message the current user already sent with this client message id, or null.
    /// Call after the access checks, so a retry cannot reveal anything the sender may no longer see.
    /// </summary>
    public async Task<MessageResponse?> FindExistingAsync(
        Guid? clientMessageId,
        MessageLocation location,
        CancellationToken cancellationToken)
    {
        if (clientMessageId is not { } id)
            return null;

        var userId = _currentUserService.UserId;

        var existing = await _messageRepository.GetBySenderAndClientMessageIdAsync(
            userId,
            id,
            cancellationToken);

        if (existing is null)
            return null;

        if (existing.ChannelId != location.ChannelId ||
            existing.ConversationId != location.ConversationId)
        {
            throw new ConflictException(
                "This client message id was already used for a message elsewhere.");
        }

        var message = await _messageRepository.GetByIdWithDetailsAsync(existing.Id, cancellationToken)
            ?? throw new KeyNotFoundException("Message was not found.");

        // A retry can arrive after others reacted; return the message as it is now.
        var reactions = await _reactionRepository.GetByMessageIdsAsync([message.Id], cancellationToken);
        var reactionsByMessage = MessageResponseMapper.GroupReactions(reactions, userId);

        return MessageResponseMapper.ToResponse(
            message,
            reactionsByMessage.GetValueOrDefault(message.Id, []));
    }

    /// <summary>
    /// Loads the message a concurrent retry saved first, after <see cref="DuplicateClientMessageException"/>.
    /// </summary>
    public async Task<MessageResponse> GetExistingAsync(
        Guid? clientMessageId,
        MessageLocation location,
        CancellationToken cancellationToken)
    {
        return await FindExistingAsync(clientMessageId, location, cancellationToken)
            ?? throw new InvalidOperationException("The duplicate message was not found.");
    }
}
