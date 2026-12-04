using Application.Common.Exceptions;
using Application.Common.Interfaces;
using Application.Features.Notifications.Common;
using Domain.Entities;
using Domain.Enums;
using MediatR;

namespace Application.Features.Messages.Commands.SendMessage;

public sealed class SendMessageCommandHandler
    : IRequestHandler<SendMessageCommand, Guid>
{
    private readonly IMessageRepository _messageRepository;
    private readonly ISpaceRepository _spaceRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IApplicationDbContext _context;
    private readonly MessageNotificationFactory _notificationFactory;
    private readonly INotificationRepository _notificationRepository;
    private readonly IUserNotificationPublisher _notificationPublisher;

    public SendMessageCommandHandler(
        IMessageRepository messageRepository,
        ISpaceRepository spaceRepository,
        ICurrentUserService currentUserService,
        IApplicationDbContext context,
        MessageNotificationFactory notificationFactory,
        INotificationRepository notificationRepository,
        IUserNotificationPublisher notificationPublisher)
    {
        _messageRepository = messageRepository;
        _spaceRepository = spaceRepository;
        _currentUserService = currentUserService;
        _context = context;
        _notificationFactory = notificationFactory;
        _notificationRepository = notificationRepository;
        _notificationPublisher = notificationPublisher;
    }

    public async Task<Guid> Handle(
        SendMessageCommand request,
        CancellationToken cancellationToken)
    {
        var channel = await _spaceRepository.GetChannelByIdAsync(
            request.ChannelId,
            cancellationToken);

        if (channel is null)
        {
            throw new KeyNotFoundException("Channel was not found.");
        }

        if (channel.Type != ChannelType.Text)
        {
            throw new ConflictException(
                "Messages can only be sent to text channels.");
        }

        var member = await _spaceRepository.GetMemberAsync(
            channel.SpaceId,
            _currentUserService.UserId,
            cancellationToken);

        if (member is null)
        {
            throw new ForbiddenAccessException(
                "You are not a member of this space.");
        }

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

        return message.Id;
    }
}