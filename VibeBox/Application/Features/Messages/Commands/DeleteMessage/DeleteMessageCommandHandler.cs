using Application.Common.Interfaces;
using Application.Features.Messages.Common;
using Domain.Entities;
using Application.Common.Models;
using MediatR;

namespace Application.Features.Messages.Commands.DeleteMessage;

public sealed class DeleteMessageCommandHandler
    : IRequestHandler<DeleteMessageCommand>
{
    private readonly OwnMessageAccessor _ownMessageAccessor;
    private readonly IMessageRepository _messageRepository;
    private readonly IApplicationDbContext _context;
    private readonly INotificationRepository _notificationRepository;
    private readonly IUserNotificationPublisher _notificationPublisher;
    private readonly IRealtimeEventPublisher _realtimePublisher;

    public DeleteMessageCommandHandler(
        OwnMessageAccessor ownMessageAccessor,
        IMessageRepository messageRepository,
        IApplicationDbContext context,
        INotificationRepository notificationRepository,
        IUserNotificationPublisher notificationPublisher,
        IRealtimeEventPublisher realtimePublisher)
    {
        _ownMessageAccessor = ownMessageAccessor;
        _messageRepository = messageRepository;
        _context = context;
        _notificationRepository = notificationRepository;
        _notificationPublisher = notificationPublisher;
        _realtimePublisher = realtimePublisher;
    }

    public async Task Handle(
        DeleteMessageCommand request,
        CancellationToken cancellationToken)
    {
        var message = await _ownMessageAccessor.GetAsync(
            request.ChannelId,
            request.ConversationId,
            request.MessageId,
            cancellationToken);

        // Notifications about this message cascade with it; their recipients' counters must refresh.
        var notificationRecipientIds = await _notificationRepository.GetRecipientIdsForMessageAsync(
            message.Id,
            cancellationToken);

        var now = DateTime.UtcNow;

        foreach (var attachment in message.Attachments)
        {
            _context.AddStorageDeletionOutboxMessage(
                new StorageDeletionOutboxMessage(
                    Guid.NewGuid(),
                    attachment.StorageKey,
                    now));
        }

        // Reactions and attachment rows cascade; replies keep their content and lose the reference (SET NULL).
        _messageRepository.Remove(message);

        await _context.SaveChangesAsync(cancellationToken);

        await _notificationPublisher.PublishChangedAsync(
            notificationRecipientIds,
            cancellationToken);

        await _realtimePublisher.MessageDeletedAsync(
            new MessageLocation(request.ChannelId, request.ConversationId),
            request.MessageId,
            cancellationToken);
    }
}
