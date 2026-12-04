using Application.Common.Interfaces;
using Application.Common.Models;
using MediatR;

namespace Application.Features.Notifications.Queries.GetNotifications;

public sealed class GetNotificationsQueryHandler
    : IRequestHandler<GetNotificationsQuery, IReadOnlyList<NotificationResponse>>
{
    private readonly INotificationRepository _notificationRepository;
    private readonly ICurrentUserService _currentUserService;

    public GetNotificationsQueryHandler(
        INotificationRepository notificationRepository,
        ICurrentUserService currentUserService)
    {
        _notificationRepository = notificationRepository;
        _currentUserService = currentUserService;
    }

    public Task<IReadOnlyList<NotificationResponse>> Handle(
        GetNotificationsQuery request,
        CancellationToken cancellationToken)
    {
        return _notificationRepository.GetForUserAsync(
            _currentUserService.UserId,
            request.BeforeNotificationId,
            request.Limit,
            cancellationToken);
    }
}
