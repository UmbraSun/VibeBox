using Application.Common.Interfaces;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence.Repositories;

public sealed class MessageRepository : IMessageRepository
{
    private readonly ApplicationDbContext _context;

    public MessageRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(
        Message message,
        CancellationToken cancellationToken)
    {
        await _context.Messages.AddAsync(message, cancellationToken);
    }

    public async Task<IReadOnlyList<Message>> GetByChannelAsync(
        Guid channelId,
        Guid? beforeMessageId,
        int limit,
        CancellationToken cancellationToken)
    {
        var query = _context.Messages
            .AsNoTracking()
            .Where(message => message.ChannelId == channelId);

        if (beforeMessageId.HasValue)
        {
            var cursor = await _context.Messages
                .AsNoTracking()
                .Where(message =>
                    message.Id == beforeMessageId.Value &&
                    message.ChannelId == channelId)
                .Select(message => new
                {
                    message.CreatedAtUtc,
                    message.Id
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (cursor is null)
            {
                return Array.Empty<Message>();
            }

            // Equivalent to "older than the cursor", but the redundant <= bound lets PostgreSQL
            // seek the (…, CreatedAtUtc) index instead of scanning back from the newest row.
            query = query.Where(message =>
                message.CreatedAtUtc <= cursor.CreatedAtUtc &&
                (message.CreatedAtUtc < cursor.CreatedAtUtc ||
                 message.Id.CompareTo(cursor.Id) < 0));
        }

        var messages = await query
            .Include(message => message.Sender)
            .Include(message => message.ReplyToMessage)
                .ThenInclude(reply => reply!.Sender)
            .Include(message => message.Attachments)
            .OrderByDescending(message => message.CreatedAtUtc)
            .ThenByDescending(message => message.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);

        messages.Reverse();

        return messages;
    }

    public async Task<MessageAttachment?> GetAttachmentByIdAsync(
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        return await _context.MessageAttachments
            .AsNoTracking()
            .Include(attachment => attachment.Message)
                .ThenInclude(message => message.Channel)
            .Include(attachment => attachment.Message)
                .ThenInclude(message => message.Conversation)
            .FirstOrDefaultAsync(
                attachment => attachment.Id == attachmentId,
                cancellationToken);
    }

    public Task<Message?> GetBySenderAndClientMessageIdAsync(
        Guid senderId,
        Guid clientMessageId,
        CancellationToken cancellationToken)
    {
        return _context.Messages
            .AsNoTracking()
            .FirstOrDefaultAsync(
                message => message.SenderId == senderId && message.ClientMessageId == clientMessageId,
                cancellationToken);
    }

    public async Task<Message?> GetByIdAsync(
        Guid messageId,
        CancellationToken cancellationToken)
    {
        return await _context.Messages
            .Include(message => message.Attachments)
            .FirstOrDefaultAsync(
                message => message.Id == messageId,
                cancellationToken);
    }

    public async Task<IReadOnlyList<Message>> GetByIdsWithDetailsAsync(
        IReadOnlyCollection<Guid> messageIds,
        CancellationToken cancellationToken)
    {
        if (messageIds.Count == 0)
            return [];

        return await _context.Messages
            .AsNoTracking()
            .Where(message => messageIds.Contains(message.Id))
            .Include(message => message.Sender)
            .Include(message => message.Attachments)
            .Include(message => message.ReplyToMessage)
                .ThenInclude(reply => reply!.Sender)
            .OrderBy(message => message.CreatedAtUtc)
            .ThenBy(message => message.Id)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
    }

    public async Task<Message?> GetByIdWithDetailsAsync(
        Guid messageId,
        CancellationToken cancellationToken)
    {
        return await _context.Messages
            .AsNoTracking()
            .Include(message => message.Sender)
            .Include(message => message.Attachments)
            .Include(message => message.ReplyToMessage)
                .ThenInclude(reply => reply!.Sender)
            .FirstOrDefaultAsync(
                message => message.Id == messageId,
                cancellationToken);
    }

    public async Task<IReadOnlyList<Message>> GetByConversationAsync(
        Guid conversationId,
        Guid? beforeMessageId,
        int limit,
        CancellationToken cancellationToken)
    {
        var query = _context.Messages
            .AsNoTracking()
            .Where(message => message.ConversationId == conversationId);

        if (beforeMessageId.HasValue)
        {
            var cursor = await _context.Messages
                .AsNoTracking()
                .Where(message =>
                    message.Id == beforeMessageId.Value &&
                    message.ConversationId == conversationId)
                .Select(message => new
                {
                    message.CreatedAtUtc,
                    message.Id
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (cursor is null)
            {
                return Array.Empty<Message>();
            }

            // Equivalent to "older than the cursor", but the redundant <= bound lets PostgreSQL
            // seek the (…, CreatedAtUtc) index instead of scanning back from the newest row.
            query = query.Where(message =>
                message.CreatedAtUtc <= cursor.CreatedAtUtc &&
                (message.CreatedAtUtc < cursor.CreatedAtUtc ||
                 message.Id.CompareTo(cursor.Id) < 0));
        }

        var messages = await query
            .Include(message => message.Sender)
            .Include(message => message.ReplyToMessage)
                .ThenInclude(reply => reply!.Sender)
            .Include(message => message.Attachments)
            .OrderByDescending(message => message.CreatedAtUtc)
            .ThenByDescending(message => message.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);

        messages.Reverse();

        return messages;
    }

    public void Remove(Message message)
    {
        _context.Messages.Remove(message);
    }
}