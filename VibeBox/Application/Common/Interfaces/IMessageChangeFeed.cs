using Application.Common.Models;

namespace Application.Common.Interfaces;

/// <summary>
/// Reports message changes (created, edited, reactions changed, deleted) in a channel or conversation
/// between two cursors. A cursor holds a PostgreSQL transaction id: the oldest transaction still running
/// when it was taken, so every change committed before it is visible and none is skipped (SCALING.md, D5).
/// </summary>
public interface IMessageChangeFeed
{
    /// <summary>Returns a cursor such that every change visible later with a smaller id is already committed.</summary>
    Task<ChangeCursor> GetCursorAsync(CancellationToken cancellationToken);

    /// <summary>Messages created or changed in [since, until), oldest change first, at most <paramref name="limit"/>.</summary>
    Task<IReadOnlyList<Guid>> GetChangedMessageIdsAsync(
        MessageLocation location,
        ulong since,
        ulong until,
        int limit,
        CancellationToken cancellationToken);

    /// <summary>Messages deleted in [since, until), at most <paramref name="limit"/>.</summary>
    Task<IReadOnlyList<Guid>> GetDeletedMessageIdsAsync(
        MessageLocation location,
        ulong since,
        ulong until,
        int limit,
        CancellationToken cancellationToken);
}
