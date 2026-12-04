namespace Application.Common.Interfaces;

/// <summary>
/// Tells connected clients that a user's notifications changed so they can refresh them.
/// Call only after the changes have been saved.
/// </summary>
public interface IUserNotificationPublisher
{
    Task PublishChangedAsync(
        IEnumerable<Guid> userIds,
        CancellationToken cancellationToken);
}
