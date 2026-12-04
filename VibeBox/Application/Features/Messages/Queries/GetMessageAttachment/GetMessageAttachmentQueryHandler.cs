using Application.Common.Exceptions;
using Application.Common.Interfaces;
using Application.Features.Spaces.Common;
using MediatR;

namespace Application.Features.Messages.Queries.GetMessageAttachment;

public sealed class GetMessageAttachmentQueryHandler
    : IRequestHandler<GetMessageAttachmentQuery, MessageAttachmentDownload>
{
    private readonly IMessageRepository _messageRepository;
    private readonly SpaceAccessGuard _spaceAccessGuard;
    private readonly IConversationRepository _conversationRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IObjectStorageService _objectStorage;

    public GetMessageAttachmentQueryHandler(
        IMessageRepository messageRepository,
        SpaceAccessGuard spaceAccessGuard,
        IConversationRepository conversationRepository,
        ICurrentUserService currentUserService,
        IObjectStorageService objectStorage)
    {
        _messageRepository = messageRepository;
        _spaceAccessGuard = spaceAccessGuard;
        _conversationRepository = conversationRepository;
        _currentUserService = currentUserService;
        _objectStorage = objectStorage;
    }

    public async Task<MessageAttachmentDownload> Handle(
        GetMessageAttachmentQuery request,
        CancellationToken cancellationToken)
    {
        var attachment = await _messageRepository.GetAttachmentByIdAsync(
            request.AttachmentId,
            cancellationToken);

        if (attachment is null)
            throw new KeyNotFoundException("Attachment was not found.");

        var message = attachment.Message;
        var userId = _currentUserService.UserId;

        if (message.ChannelId.HasValue)
        {
            var channel = message.Channel;

            if (channel is null || channel.Id != message.ChannelId.Value)
                throw new KeyNotFoundException("Attachment was not found.");

            await _spaceAccessGuard.EnsureMemberAsync(channel.SpaceId, cancellationToken);
        }
        else if (message.ConversationId.HasValue)
        {
            var conversation = await _conversationRepository.GetByIdForMemberAsync(
                message.ConversationId.Value,
                userId,
                cancellationToken);

            if (conversation is null)
                throw new KeyNotFoundException("Conversation not found.");
        }
        else
        {
            throw new InvalidOperationException(
                "Attachment message has no associated channel or conversation.");
        }

        var stream = await _objectStorage.DownloadAsync(
            attachment.StorageKey,
            cancellationToken);

        if (stream is null)
            throw new KeyNotFoundException("Attachment file was not found.");

        return new MessageAttachmentDownload(
            stream,
            attachment.FileName,
            attachment.ContentType);
    }
}