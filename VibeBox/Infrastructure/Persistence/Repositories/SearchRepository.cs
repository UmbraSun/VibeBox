using System.Text.RegularExpressions;
using Application.Common.Interfaces;
using Application.Common.Models;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence.Repositories;

public sealed partial class SearchRepository : ISearchRepository
{
    // Must match the expression of IX_messages_Content_FullText, or PostgreSQL cannot use the index.
    // 'simple' does no stemming, which suits mixed-language chats.
    private const string TextSearchConfiguration = "simple";
    private const int MaxQueryWords = 8;
    private const char LikeEscapeCharacter = '\\';

    private readonly ApplicationDbContext _context;

    public SearchRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<MessageSearchResult>> SearchMessagesAsync(
        Guid userId,
        string query,
        Guid? beforeMessageId,
        int limit,
        CancellationToken cancellationToken)
    {
        var tsQuery = BuildPrefixTsQuery(query);

        if (tsQuery is null)
            return Array.Empty<MessageSearchResult>();

        var messages = _context.Messages
            .AsNoTracking()
            .Where(message =>
                EF.Functions.ToTsVector(TextSearchConfiguration, message.Content!)
                    .Matches(EF.Functions.ToTsQuery(TextSearchConfiguration, tsQuery)))
            .Where(message =>
                (message.ChannelId != null &&
                 message.Channel!.Space.Members.Any(member => member.UserId == userId)) ||
                (message.ConversationId != null &&
                 message.Conversation!.Members.Any(member => member.UserId == userId)));

        if (beforeMessageId.HasValue)
        {
            var cursor = await _context.Messages
                .AsNoTracking()
                .Where(message => message.Id == beforeMessageId.Value)
                .Select(message => new { message.CreatedAtUtc, message.Id })
                .FirstOrDefaultAsync(cancellationToken);

            if (cursor is null)
                return Array.Empty<MessageSearchResult>();

            messages = messages.Where(message =>
                message.CreatedAtUtc < cursor.CreatedAtUtc ||
                (message.CreatedAtUtc == cursor.CreatedAtUtc &&
                 message.Id.CompareTo(cursor.Id) < 0));
        }

        return await messages
            .OrderByDescending(message => message.CreatedAtUtc)
            .ThenByDescending(message => message.Id)
            .Take(limit)
            .Select(message => new MessageSearchResult(
                message.Id,
                message.Content,
                message.SenderId,
                message.Sender.DisplayName,
                message.Sender.AvatarId,
                message.CreatedAtUtc,
                message.Channel != null ? message.Channel.SpaceId : null,
                message.Channel != null ? message.Channel.Space.Name : null,
                message.ChannelId,
                message.Channel != null ? message.Channel.Name : null,
                message.ConversationId,
                message.Conversation == null
                    ? null
                    : message.Conversation.Name ??
                      message.Conversation.Members
                          .Where(member => member.UserId != userId)
                          .Select(member => member.User.DisplayName)
                          .FirstOrDefault()))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SpaceSearchResult>> SearchSpacesAsync(
        Guid userId,
        string query,
        int limit,
        CancellationToken cancellationToken)
    {
        var pattern = ToContainsPattern(query);

        return await _context.Spaces
            .AsNoTracking()
            .Where(space =>
                space.Members.Any(member => member.UserId == userId) &&
                EF.Functions.ILike(space.Name, pattern, LikeEscapeCharacter.ToString()))
            .OrderBy(space => space.Name)
            .Take(limit)
            .Select(space => new SpaceSearchResult(space.Id, space.Name))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ChannelSearchResult>> SearchChannelsAsync(
        Guid userId,
        string query,
        int limit,
        CancellationToken cancellationToken)
    {
        var pattern = ToContainsPattern(query);

        return await _context.Channels
            .AsNoTracking()
            .Where(channel =>
                channel.Space.Members.Any(member => member.UserId == userId) &&
                EF.Functions.ILike(channel.Name, pattern, LikeEscapeCharacter.ToString()))
            .OrderBy(channel => channel.Name)
            .Take(limit)
            .Select(channel => new ChannelSearchResult(
                channel.Id,
                channel.Name,
                channel.Type.ToString(),
                channel.SpaceId,
                channel.Space.Name))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Turns free text into a safe tsquery: words are reduced to letters and digits
    /// (so tsquery operators cannot be injected) and combined as "word1:* &amp; word2:*".
    /// </summary>
    private static string? BuildPrefixTsQuery(string query)
    {
        var words = WordRegex()
            .Matches(query.ToLowerInvariant())
            .Select(match => match.Value)
            .Distinct()
            .Take(MaxQueryWords)
            .ToList();

        return words.Count == 0
            ? null
            : string.Join(" & ", words.Select(word => $"{word}:*"));
    }

    private static string ToContainsPattern(string query)
    {
        var escaped = query.Trim()
            .Replace(@"\", @"\\")
            .Replace("%", @"\%")
            .Replace("_", @"\_");

        return $"%{escaped}%";
    }

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordRegex();
}
