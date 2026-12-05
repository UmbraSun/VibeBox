using Application.Common.Exceptions;
using Application.Common.Interfaces;
using Application.Features.Notifications.Common;
using Domain.Entities;
using Application.Common.Models;
using Application.Features.Messages.Common;
using MediatR;
using FluentValidation;

namespace Application.Features.Conversations.Commands.SendConversationMessage;

public sealed class SendConversationMessageCommandHandler
    : IRequestHandler<SendConversationMessageCommand, MessageResponse>
{
    private readonly IMessageRepository _messageRepository;
    private readonly IConversationRepository _conversationRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IApplicationDbContext _context;
    private readonly MessageNotificationFactory _notificationFactory;
    private readonly INotificationRepository _notificationRepository;
    private readonly IUserNotificationPublisher _notificationPublisher;
    private readonly IRealtimeEventPublisher _realtimePublisher;
    private readonly MessageSendDeduplicator _deduplicator;

    public SendConversationMessageCommandHandler(
        IMessageRepository messageRepository,
        IConversationRepository conversationRepository,
        ICurrentUserService currentUserService,
        IApplicationDbContext context,
        MessageNotificationFactory notificationFactory,
        INotificationRepository notificationRepository,
        IUserNotificationPublisher notificationPublisher,
        IRealtimeEventPublisher realtimePublisher,
        MessageSendDeduplicator deduplicator)
    {
        _messageRepository = messageRepository;
        _conversationRepository = conversationRepository;
        _currentUserService = currentUserService;
        _context = context;
        _notificationFactory = notificationFactory;
        _notificationRepository = notificationRepository;
        _notificationPublisher = notificationPublisher;
        _realtimePublisher = realtimePublisher;
        _deduplicator = deduplicator;
    }

    public async Task<MessageResponse> Handle(
        SendConversationMessageCommand request,
        CancellationToken cancellationToken)
    {
        var currentUserId = _currentUserService.UserId;

        var conversation = await _conversationRepository.GetByIdForMemberAsync(
            request.ConversationId,
            currentUserId,
            cancellationToken);

        if (conversation is null)
        {
            throw new KeyNotFoundException("Conversation was not found.");
        }

        var location = MessageLocation.Conversation(conversation.Id);

        var existing = await _deduplicator.FindExistingAsync(request.ClientMessageId, location, cancellationToken);

        if (existing is not null)
            return existing;

        var content = request.Content.Trim();

        if (string.IsNullOrWhiteSpace(content))
        {
            throw new ValidationException(
                "Message content cannot be empty.");
        }

        Guid? replyToSenderId = null;

        if (request.ReplyToMessageId.HasValue)
        {
            var replyToMessage = await _messageRepository.GetByIdAsync(
                request.ReplyToMessageId.Value,
                cancellationToken);

            if (replyToMessage is null)
                throw new KeyNotFoundException("Reply message was not found.");

            if (replyToMessage.ConversationId != conversation.Id)
            {
                throw new ConflictException(
                    "Reply message must belong to the same conversation.");
            }

            replyToSenderId = replyToMessage.SenderId;
        }

        var createdAtUtc = DateTime.UtcNow;

        var message = Message.CreateForConversation(
            Guid.NewGuid(),
            conversation.Id,
            currentUserId,
            content,
            createdAtUtc,
            request.ReplyToMessageId,
            request.ClientMessageId);

        conversation.UpdateLastMessageAt(createdAtUtc);

        var notifications = await _notificationFactory.CreateAsync(
            message,
            null,
            replyToSenderId,
            cancellationToken);

        _notificationRepository.AddRange(notifications);

        await _messageRepository.AddAsync(message, cancellationToken);

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DuplicateClientMessageException)
        {
            // A concurrent retry of the same send was saved first.
            return await _deduplicator.GetExistingAsync(request.ClientMessageId, location, cancellationToken);
        }

        await _notificationPublisher.PublishChangedAsync(
            notifications.Select(notification => notification.UserId),
            cancellationToken);

        var response = await MessageResponseMapper.LoadNewMessageAsync(
            _messageRepository,
            message.Id,
            cancellationToken);

        await _realtimePublisher.MessageCreatedAsync(location, response, cancellationToken);

        return response;
    }
}