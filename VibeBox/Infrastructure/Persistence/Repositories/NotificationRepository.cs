using Application.Common.Interfaces;
using Application.Common.Models;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence.Repositories;

public sealed class NotificationRepository : INotificationRepository
{
    private const int MessagePreviewLength = 120;

    private readonly ApplicationDbContext _context;

    public NotificationRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public void AddRange(IEnumerable<Notification> notifications)
    {
        _context.Notifications.AddRange(notifications);
    }

    public async Task<IReadOnlyList<NotificationResponse>> GetForUserAsync(
        Guid userId,
        Guid? beforeNotificationId,
        int limit,
        CancellationToken cancellationToken)
    {
        var query = AccessibleForUser(userId);

        if (beforeNotificationId.HasValue)
        {
            var cursor = await _context.Notifications
                .AsNoTracking()
                .Where(notification =>
                    notification.Id == beforeNotificationId.Value &&
                    notification.UserId == userId)
                .Select(notification => new
                {
                    notification.CreatedAtUtc,
                    notification.Id
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (cursor is null)
                return Array.Empty<NotificationResponse>();

            // Equivalent to "older than the cursor", but the redundant <= bound lets PostgreSQL
            // seek the (…, CreatedAtUtc) index instead of scanning back from the newest row.
            query = query.Where(notification =>
                notification.CreatedAtUtc <= cursor.CreatedAtUtc &&
                (notification.CreatedAtUtc < cursor.CreatedAtUtc ||
                 notification.Id.CompareTo(cursor.Id) < 0));
        }

        var notifications = await query
            .OrderByDescending(notification => notification.CreatedAtUtc)
            .ThenByDescending(notification => notification.Id)
            .Take(limit)
            .Select(notification => new NotificationResponse(
                notification.Id,
                notification.Type,
                notification.ActorId,
                notification.Actor.Email,
                notification.Actor.DisplayName,
                notification.SpaceId,
                notification.Space != null ? notification.Space.Name : null,
                notification.ChannelId,
                notification.Channel != null ? notification.Channel.Name : null,
                notification.ConversationId,
                notification.Conversation != null ? notification.Conversation.Name : null,
                notification.MessageId,
                notification.Message != null ? notification.Message.Content : null,
                notification.CreatedAtUtc,
                notification.ReadAtUtc))
            .ToListAsync(cancellationToken);

        return notifications
            .Select(notification => notification with
            {
                MessagePreview = Truncate(notification.MessagePreview)
            })
            .ToList();
    }

    public Task<int> GetUnreadCountAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        return AccessibleForUser(userId)
            .CountAsync(
                notification => notification.ReadAtUtc == null,
                cancellationToken);
    }

    public Task<int> MarkAsReadAsync(
        Guid userId,
        Guid? notificationId,
        DateTime readAtUtc,
        CancellationToken cancellationToken)
    {
        var query = _context.Notifications
            .Where(notification =>
                notification.UserId == userId &&
                notification.ReadAtUtc == null);

        if (notificationId.HasValue)
        {
            query = query.Where(notification =>
                notification.Id == notificationId.Value);
        }

        return query.ExecuteUpdateAsync(
            setters => setters.SetProperty(
                notification => notification.ReadAtUtc,
                readAtUtc),
            cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetRecipientIdsForMessageAsync(
        Guid messageId,
        CancellationToken cancellationToken)
    {
        return await _context.Notifications
            .AsNoTracking()
            .Where(notification => notification.MessageId == messageId)
            .Select(notification => notification.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    // Hides notifications from spaces or conversations the user has since left,
    // so message previews are never shown to former members.
    private IQueryable<Notification> AccessibleForUser(Guid userId)
    {
        return _context.Notifications
            .AsNoTracking()
            .Where(notification =>
                notification.UserId == userId &&
                (notification.SpaceId == null ||
                 _context.SpaceMembers.Any(member =>
                     member.SpaceId == notification.SpaceId &&
                     member.UserId == userId)) &&
                (notification.ConversationId == null ||
                 _context.ConversationMembers.Any(member =>
                     member.ConversationId == notification.ConversationId &&
                     member.UserId == userId)));
    }

    private static string? Truncate(string? content)
    {
        return content is { Length: > MessagePreviewLength }
            ? string.Concat(content.AsSpan(0, MessagePreviewLength), "…")
            : content;
    }
}
