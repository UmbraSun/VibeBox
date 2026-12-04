using Application.Common.Models;
using Domain.Entities;

namespace Application.Common.Interfaces;

/// <summary>
/// Stores and queries user notifications. Reads only return notifications whose space or
/// conversation the user can still access.
/// </summary>
public interface INotificationRepository
{
    void AddRange(IEnumerable<Notification> notifications);

    /// <summary>
    /// Returns the user's notifications, newest first, optionally older than <paramref name="beforeNotificationId"/>.
    /// </summary>
    Task<IReadOnlyList<NotificationResponse>> GetForUserAsync(
        Guid userId,
        Guid? beforeNotificationId,
        int limit,
        CancellationToken cancellationToken);

    Task<int> GetUnreadCountAsync(
        Guid userId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Marks one notification (or all when <paramref name="notificationId"/> is null) as read.
    /// Executes immediately and returns the number of notifications changed.
    /// </summary>
    Task<int> MarkAsReadAsync(
        Guid userId,
        Guid? notificationId,
        DateTime readAtUtc,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> GetRecipientIdsForMessageAsync(
        Guid messageId,
        CancellationToken cancellationToken);
}
