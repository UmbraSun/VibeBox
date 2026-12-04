using Application.Common.Models;

namespace Application.Common.Interfaces;

/// <summary>
/// Searches only what the user can access: spaces they belong to (and their channels)
/// and conversations they are a member of.
/// </summary>
public interface ISearchRepository
{
    /// <summary>
    /// Full-text search over message content, newest first. Every word must occur,
    /// matched as a word prefix ("hel" finds "hello"). Paged with a "before message" cursor.
    /// </summary>
    Task<IReadOnlyList<MessageSearchResult>> SearchMessagesAsync(
        Guid userId,
        string query,
        Guid? beforeMessageId,
        int limit,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<SpaceSearchResult>> SearchSpacesAsync(
        Guid userId,
        string query,
        int limit,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ChannelSearchResult>> SearchChannelsAsync(
        Guid userId,
        string query,
        int limit,
        CancellationToken cancellationToken);
}
