using Application.Common.Exceptions;
using Application.Common.Interfaces;
using Domain.Entities;
using FluentValidation;

namespace Application.Features.Messages.Common;

/// <summary>
/// Loads a message that the current user is allowed to modify: it must belong to the given
/// channel or conversation, be authored by the current user, and the user must still have access to its context.
/// </summary>
public sealed class OwnMessageAccessor
{
    private readonly IMessageRepository _messageRepository;
    private readonly ISpaceRepository _spaceRepository;
    private readonly IConversationRepository _conversationRepository;
    private readonly ICurrentUserService _currentUserService;

    public OwnMessageAccessor(
        IMessageRepository messageRepository,
        ISpaceRepository spaceRepository,
        IConversationRepository conversationRepository,
        ICurrentUserService currentUserService)
    {
        _messageRepository = messageRepository;
        _spaceRepository = spaceRepository;
        _conversationRepository = conversationRepository;
        _currentUserService = currentUserService;
    }

    public async Task<Message> GetAsync(
        Guid? channelId,
        Guid? conversationId,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        if (channelId.HasValue == conversationId.HasValue)
        {
            throw new ValidationException(
                "Exactly one of ChannelId or ConversationId must be specified.");
        }

        var currentUserId = _currentUserService.UserId;

        var message = await _messageRepository.GetByIdAsync(
            messageId,
            cancellationToken);

        if (message is null ||
            message.ChannelId != channelId ||
            message.ConversationId != conversationId)
        {
            throw new KeyNotFoundException("Message was not found.");
        }

        if (message.SenderId != currentUserId)
        {
            throw new ForbiddenAccessException(
                "You can only modify your own messages.");
        }

        if (channelId.HasValue)
        {
            var channel = await _spaceRepository.GetChannelByIdAsync(
                channelId.Value,
                cancellationToken);

            if (channel is null)
                throw new KeyNotFoundException("Channel was not found.");

            var member = await _spaceRepository.GetMemberAsync(
                channel.SpaceId,
                currentUserId,
                cancellationToken);

            if (member is null)
            {
                throw new ForbiddenAccessException(
                    "You are not a member of this space.");
            }
        }
        else
        {
            var conversation = await _conversationRepository.GetByIdForMemberAsync(
                conversationId!.Value,
                currentUserId,
                cancellationToken);

            if (conversation is null)
                throw new KeyNotFoundException("Conversation was not found.");
        }

        return message;
    }
}
