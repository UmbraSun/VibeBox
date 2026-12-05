using System.Globalization;
using Application.Common.Interfaces;
using Application.Common.Models;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence.ChangeFeed;

/// <summary>
/// Reads the "ChangeXid" column of messages and the message_tombstones table, both maintained by
/// database triggers (migration AddMessageChangeFeed), so no write path can forget to record a change.
/// </summary>
public sealed class MessageChangeFeed : IMessageChangeFeed
{
    private readonly ApplicationDbContext _context;

    public MessageChangeFeed(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<ChangeCursor> GetCursorAsync(CancellationToken cancellationToken)
    {
        // The current WAL file name starts with the timeline in hex. Unlike pg_control_checkpoint(), it
        // changes the moment a standby is promoted, before any transaction on the new timeline.
        var value = await _context.Database
            .SqlQueryRaw<string>("""
                SELECT substr(pg_walfile_name(pg_current_wal_lsn()), 1, 8)
                    || '.' || pg_snapshot_xmin(pg_current_snapshot())::text AS "Value"
                """)
            .SingleAsync(cancellationToken);

        var separator = value.IndexOf('.');
        return new ChangeCursor(
            Convert.ToInt64(value[..separator], 16),
            ulong.Parse(value[(separator + 1)..], CultureInfo.InvariantCulture));
    }

    public async Task<IReadOnlyList<Guid>> GetChangedMessageIdsAsync(
        MessageLocation location,
        ulong since,
        ulong until,
        int limit,
        CancellationToken cancellationToken)
    {
        var sql = location.ChannelId.HasValue ? ChangedInChannelSql : ChangedInConversationSql;
        return await QueryIdsAsync(sql, location, since, until, limit, cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetDeletedMessageIdsAsync(
        MessageLocation location,
        ulong since,
        ulong until,
        int limit,
        CancellationToken cancellationToken)
    {
        var sql = location.ChannelId.HasValue ? DeletedInChannelSql : DeletedInConversationSql;
        return await QueryIdsAsync(sql, location, since, until, limit, cancellationToken);
    }

    private async Task<IReadOnlyList<Guid>> QueryIdsAsync(
        string sql,
        MessageLocation location,
        ulong since,
        ulong until,
        int limit,
        CancellationToken cancellationToken)
    {
        // xid8 has no .NET mapping, so cursors travel as text and are cast in SQL.
        return await _context.Database
            .SqlQueryRaw<Guid>(
                sql,
                location.ChannelId ?? location.ConversationId!.Value,
                since.ToString(),
                until.ToString(),
                limit)
            .ToListAsync(cancellationToken);
    }

    private const string ChangedInChannelSql = """
        SELECT "Id" AS "Value" FROM messages
        WHERE "ChannelId" = {0} AND "ChangeXid" >= {1}::xid8 AND "ChangeXid" < {2}::xid8
        ORDER BY "ChangeXid" LIMIT {3}
        """;

    private const string ChangedInConversationSql = """
        SELECT "Id" AS "Value" FROM messages
        WHERE "ConversationId" = {0} AND "ChangeXid" >= {1}::xid8 AND "ChangeXid" < {2}::xid8
        ORDER BY "ChangeXid" LIMIT {3}
        """;

    private const string DeletedInChannelSql = """
        SELECT "MessageId" AS "Value" FROM message_tombstones
        WHERE "ChannelId" = {0} AND "ChangeXid" >= {1}::xid8 AND "ChangeXid" < {2}::xid8
        ORDER BY "ChangeXid" LIMIT {3}
        """;

    private const string DeletedInConversationSql = """
        SELECT "MessageId" AS "Value" FROM message_tombstones
        WHERE "ConversationId" = {0} AND "ChangeXid" >= {1}::xid8 AND "ChangeXid" < {2}::xid8
        ORDER BY "ChangeXid" LIMIT {3}
        """;
}
