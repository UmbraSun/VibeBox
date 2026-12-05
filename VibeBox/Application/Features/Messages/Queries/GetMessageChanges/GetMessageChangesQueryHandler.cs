using Application.Common.Interfaces;
using Application.Common.Models;
using Application.Features.Messages.Common;
using Application.Features.Spaces.Common;
using Domain.Enums;
using FluentValidation;
using MediatR;

namespace Application.Features.Messages.Queries.GetMessageChanges;

public sealed class GetMessageChangesQueryHandler
    : IRequestHandler<GetMessageChangesQuery, MessageChangesResponse>
{
    /// <summary>More changes than this mean the client was away long enough that reloading is cheaper.</summary>
    public const int MaxChanges = 200;

    private readonly IMessageChangeFeed _changeFeed;
    private readonly IMessageRepository _messageRepository;
    private readonly IMessageReactionRepository _reactionRepository;
    private readonly IConversationRepository _conversationRepository;
    private readonly SpaceAccessGuard _spaceAccessGuard;
    private readonly ICurrentUserService _currentUserService;

    public GetMessageChangesQueryHandler(
        IMessageChangeFeed changeFeed,
        IMessageRepository messageRepository,
        IMessageReactionRepository reactionRepository,
        IConversationRepository conversationRepository,
        SpaceAccessGuard spaceAccessGuard,
        ICurrentUserService currentUserService)
    {
        _changeFeed = changeFeed;
        _messageRepository = messageRepository;
        _reactionRepository = reactionRepository;
        _conversationRepository = conversationRepository;
        _spaceAccessGuard = spaceAccessGuard;
        _currentUserService = currentUserService;
    }

    public async Task<MessageChangesResponse> Handle(
        GetMessageChangesQuery request,
        CancellationToken cancellationToken)
    {
        await EnsureAccessAsync(request.Location, cancellationToken);

        var cursor = await _changeFeed.GetCursorAsync(cancellationToken);

        if (request.Since is null)
            return new MessageChangesResponse(cursor.ToString(), [], [], false);

        // A cursor from before the timeline cursors (a bare transaction id) or from another timeline
        // (taken before a failover or a restore) cannot be compared with this one: the client reloads.
        // So does one ahead of the database, which only a restore to an earlier point can produce.
        if (!ChangeCursor.TryParse(request.Since, out var since))
        {
            if (!ulong.TryParse(request.Since, out _))
                throw new ValidationException("The cursor is invalid.");

            return new MessageChangesResponse(cursor.ToString(), [], [], true);
        }

        if (since.Timeline != cursor.Timeline || since.Xid > cursor.Xid)
            return new MessageChangesResponse(cursor.ToString(), [], [], true);

        if (since.Xid == cursor.Xid)
            return new MessageChangesResponse(cursor.ToString(), [], [], false);

        var changedIds = await _changeFeed.GetChangedMessageIdsAsync(
            request.Location, since.Xid, cursor.Xid, MaxChanges + 1, cancellationToken);

        var deletedIds = await _changeFeed.GetDeletedMessageIdsAsync(
            request.Location, since.Xid, cursor.Xid, MaxChanges + 1, cancellationToken);

        if (changedIds.Count + deletedIds.Count > MaxChanges)
            return new MessageChangesResponse(cursor.ToString(), [], [], true);

        var messages = await _messageRepository.GetByIdsWithDetailsAsync(changedIds, cancellationToken);
        var reactions = await _reactionRepository.GetByMessageIdsAsync(changedIds, cancellationToken);

        var responses = MessageResponseMapper.ToResponses(
            messages,
            MessageResponseMapper.GroupReactions(reactions, _currentUserService.UserId));

        return new MessageChangesResponse(cursor.ToString(), responses, deletedIds, false);
    }

    private async Task EnsureAccessAsync(
        MessageLocation location,
        CancellationToken cancellationToken)
    {
        if (location.ChannelId is { } channelId)
        {
            await _spaceAccessGuard.GetChannelAsync(
                channelId,
                ChannelType.Text,
                "Messages can only be retrieved from text channels.",
                cancellationToken);

            return;
        }

        var conversation = await _conversationRepository.GetByIdForMemberAsync(
            location.ConversationId!.Value,
            _currentUserService.UserId,
            cancellationToken);

        if (conversation is null)
            throw new KeyNotFoundException("Conversation was not found.");
    }
}
