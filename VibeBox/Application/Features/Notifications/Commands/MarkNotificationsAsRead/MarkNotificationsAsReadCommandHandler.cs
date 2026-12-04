using Application.Common.Interfaces;
using MediatR;

namespace Application.Features.Notifications.Commands.MarkNotificationsAsRead;

public sealed class MarkNotificationsAsReadCommandHandler
    : IRequestHandler<MarkNotificationsAsReadCommand>
{
    private readonly INotificationRepository _notificationRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUserNotificationPublisher _notificationPublisher;

    public MarkNotificationsAsReadCommandHandler(
        INotificationRepository notificationRepository,
        ICurrentUserService currentUserService,
        IUserNotificationPublisher notificationPublisher)
    {
        _notificationRepository = notificationRepository;
        _currentUserService = currentUserService;
        _notificationPublisher = notificationPublisher;
    }

    public async Task Handle(
        MarkNotificationsAsReadCommand request,
        CancellationToken cancellationToken)
    {
        var userId = _currentUserService.UserId;

        // Idempotent: an unknown or already-read notification simply changes nothing.
        var changed = await _notificationRepository.MarkAsReadAsync(
            userId,
            request.NotificationId,
            DateTime.UtcNow,
            cancellationToken);

        // Keeps the user's other open tabs in sync.
        if (changed > 0)
        {
            await _notificationPublisher.PublishChangedAsync(
                [userId],
                cancellationToken);
        }
    }
}
