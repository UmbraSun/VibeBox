using MediatR;

namespace Application.Features.Notifications.Commands.MarkNotificationsAsRead;

/// <summary>
/// Marks one notification as read, or all of the current user's notifications when <see cref="NotificationId"/> is null.
/// </summary>
public sealed record MarkNotificationsAsReadCommand(Guid? NotificationId) : IRequest;
