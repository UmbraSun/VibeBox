using Application.Common.Exceptions;
using Application.Common.Interfaces;
using Application.Features.Notifications.Common;
using Domain.Entities;
using Domain.Enums;
using Application.Common.Models;
using Application.Features.Messages.Common;
using Application.Features.Spaces.Common;
using MediatR;

namespace Application.Features.Messages.Commands.SendMessage;

public sealed class SendMessageCommandHandler
    : IRequestHandler<SendMessageCommand, MessageResponse>
{
    private readonly IMessageRepository _messageRepository;
    private readonly SpaceAccessGuard _spaceAccessGuard;
    private readonly ICurrentUserService _currentUserService;
    private readonly IApplicationDbContext _context;
    private readonly MessageNotificationFactory _notificationFactory;
    private readonly INotificationRepository _notificationRepository;
    private readonly IUserNotificationPublisher _notificationPublisher;
    private readonly IRealtimeEventPublisher _realtimePublisher;

    public SendMessageCommandHandler(
        IMessageRepository messageRepository,
        SpaceAccessGuard spaceAccessGuard,
        ICurrentUserService currentUserService,
        IApplicationDbContext context,
        MessageNotificationFactory notificationFactory,
        INotificationRepository notificationRepository,
        IUserNotificationPublisher notificationPublisher,
        IRealtimeEventPublisher realtimePublisher)
    {
        _messageRepository = messageRepository;
        _spaceAccessGuard = spaceAccessGuard;
        _currentUserService = currentUserService;
        _context = context;
        _notificationFactory = notificationFactory;
        _notificationRepository = notificationRepository;
        _notificationPublisher = notificationPublisher;
        _realtimePublisher = realtimePublisher;
    }

    public async Task<MessageResponse> Handle(
        SendMessageCommand request,
        CancellationToken cancellationToken)
    {
        var channel = await _spaceAccessGuard.GetChannelAsync(
            request.ChannelId,
            ChannelType.Text,
            "Messages can only be sent to text channels.",
            cancellationToken);

        Guid? replyToSenderId = null;

        if (request.ReplyToMessageId.HasValue)
        {
            var replyToMessage = await _messageRepository.GetByIdAsync(
                request.ReplyToMessageId.Value,
                cancellationToken);

            if (replyToMessage is null)
                throw new KeyNotFoundException("Reply message was not found.");

            if (replyToMessage.ChannelId != channel.Id)
            {
                throw new ConflictException(
                    "Reply message must belong to the same channel.");
            }

            replyToSenderId = replyToMessage.SenderId;
        }

        var message = new Message(
            Guid.NewGuid(),
            channel.Id,
            _currentUserService.UserId,
            request.Content.Trim(),
            DateTime.UtcNow,
            request.ReplyToMessageId);

        var notifications = await _notificationFactory.CreateAsync(
            message,
            channel.SpaceId,
            replyToSenderId,
            cancellationToken);

        _notificationRepository.AddRange(notifications);

        await _messageRepository.AddAsync(message, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);

        await _notificationPublisher.PublishChangedAsync(
            notifications.Select(notification => notification.UserId),
            cancellationToken);

        var response = await MessageResponseMapper.LoadNewMessageAsync(
            _messageRepository,
            message.Id,
            cancellationToken);

        await _realtimePublisher.MessageCreatedAsync(MessageLocation.Channel(channel.Id), response, cancellationToken);

        return response;
    }
}