using Application.Common.Exceptions;
using Application.Common.Interfaces;
using Domain.Entities;
using FluentValidation;
using Application.Features.Spaces.Common;
using Application.Common.Models;
using MediatR;

namespace Application.Features.Messages.Commands.ToggleMessageReaction;

public sealed class ToggleMessageReactionCommandHandler
    : IRequestHandler<ToggleMessageReactionCommand, bool>
{
    private readonly IMessageRepository _messageRepository;
    private readonly IMessageReactionRepository _reactionRepository;
    private readonly SpaceAccessGuard _spaceAccessGuard;
    private readonly IConversationRepository _conversationRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IApplicationDbContext _context;
    private readonly IRealtimeEventPublisher _realtimePublisher;

    public ToggleMessageReactionCommandHandler(
        IMessageRepository messageRepository,
        IMessageReactionRepository reactionRepository,
        SpaceAccessGuard spaceAccessGuard,
        IConversationRepository conversationRepository,
        ICurrentUserService currentUserService,
        IApplicationDbContext context,
        IRealtimeEventPublisher realtimePublisher)
    {
        _messageRepository = messageRepository;
        _reactionRepository = reactionRepository;
        _spaceAccessGuard = spaceAccessGuard;
        _conversationRepository = conversationRepository;
        _currentUserService = currentUserService;
        _context = context;
        _realtimePublisher = realtimePublisher;
    }

    public async Task<bool> Handle(
        ToggleMessageReactionCommand request,
        CancellationToken cancellationToken)
    {
        if (request.ChannelId.HasValue == request.ConversationId.HasValue)
            throw new ValidationException(
                "Exactly one parent identifier must be specified.");

        if (string.IsNullOrWhiteSpace(request.Emoji) ||
            request.Emoji.Length > 32)
            throw new ValidationException("Invalid emoji.");

        var userId = _currentUserService.UserId;

        var message = await _messageRepository.GetByIdAsync(
            request.MessageId,
            cancellationToken);

        if (message is null)
            throw new KeyNotFoundException("Message not found.");

        if (request.ChannelId.HasValue)
        {
            if (message.ChannelId != request.ChannelId.Value)
                throw new KeyNotFoundException("Message not found.");

            await _spaceAccessGuard.GetChannelAsync(
                request.ChannelId.Value,
                cancellationToken);
        }
        else
        {
            var conversation = await _conversationRepository.GetByIdForMemberAsync(
                request.ConversationId!.Value,
                userId,
                cancellationToken);

            if (conversation is null ||
                message.ConversationId != request.ConversationId)
                throw new KeyNotFoundException("Message not found.");
        }

        var existingReaction = await _reactionRepository.GetByIdAsync(
            message.Id,
            userId,
            request.Emoji,
            cancellationToken);

        var added = existingReaction is null;

        if (added)
        {
            await _reactionRepository.AddAsync(
                new MessageReaction(
                    Guid.NewGuid(),
                    message.Id,
                    userId,
                    request.Emoji,
                    DateTime.UtcNow),
                cancellationToken);
        }
        else
        {
            _reactionRepository.Remove(existingReaction!);
        }

        await _context.SaveChangesAsync(cancellationToken);

        // The resulting count makes the event idempotent for clients: an event that overlaps a
        // catch-up after a reconnect must not count the same reaction twice.
        var count = await _reactionRepository.CountAsync(message.Id, request.Emoji, cancellationToken);

        await _realtimePublisher.MessageReactionChangedAsync(
            new MessageLocation(request.ChannelId, request.ConversationId),
            message.Id,
            request.Emoji,
            userId,
            added,
            count,
            cancellationToken);

        return added;
    }
}