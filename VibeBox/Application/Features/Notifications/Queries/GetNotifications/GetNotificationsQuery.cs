using Application.Common.Models;
using MediatR;

namespace Application.Features.Notifications.Queries.GetNotifications;

public sealed record GetNotificationsQuery(
    Guid? BeforeNotificationId,
    int Limit) : IRequest<IReadOnlyList<NotificationResponse>>;
