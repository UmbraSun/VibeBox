
using Application.Common.Exceptions;
using Application.Common.Files;
using Application.Common.Interfaces;
using Application.Features.Notifications.Common;
using Domain.Entities;
using Domain.Enums;
using FluentValidation;
using Application.Common.Models;
using Application.Features.Messages.Common;
using MediatR;

namespace Application.Features.Messages.Commands.UploadMessageAttachment;

public sealed class UploadMessageAttachmentCommandHandler
    : IRequestHandler<UploadMessageAttachmentCommand, MessageResponse>
{
    private const int MaxFilesCount = 5;
    private const long MaxImageSizeBytes = 10 * 1024 * 1024;
    private const long MaxVideoSizeBytes = 100 * 1024 * 1024;
    private const long MaxTotalSizeBytes = 150 * 1024 * 1024;

    private static readonly IReadOnlyDictionary<string, string> AllowedFiles =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".png"] = "image/png",
            [".webp"] = "image/webp",
            [".gif"] = "image/gif",
            [".mp4"] = "video/mp4",
            [".webm"] = "video/webm"
        };

    private readonly IMessageRepository _messageRepository;
    private readonly ISpaceRepository _spaceRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IApplicationDbContext _context;
    private readonly IObjectStorageService _objectStorage;
    private readonly IConversationRepository _conversationRepository;
    private readonly MessageNotificationFactory _notificationFactory;
    private readonly INotificationRepository _notificationRepository;
    private readonly IUserNotificationPublisher _notificationPublisher;

    public UploadMessageAttachmentCommandHandler(
        IMessageRepository messageRepository,
        ISpaceRepository spaceRepository,
        ICurrentUserService currentUserService,
        IApplicationDbContext context,
        IObjectStorageService objectStorage,
        IConversationRepository conversationRepository,
        MessageNotificationFactory notificationFactory,
        INotificationRepository notificationRepository,
        IUserNotificationPublisher notificationPublisher)
    {
        _messageRepository = messageRepository;
        _spaceRepository = spaceRepository;
        _currentUserService = currentUserService;
        _context = context;
        _objectStorage = objectStorage;
        _conversationRepository = conversationRepository;
        _notificationFactory = notificationFactory;
        _notificationRepository = notificationRepository;
        _notificationPublisher = notificationPublisher;
    }

    public async Task<MessageResponse> Handle(
        UploadMessageAttachmentCommand request,
        CancellationToken cancellationToken)
    {
        var content = string.IsNullOrWhiteSpace(request.Content)
            ? null
            : request.Content.Trim();

        if (content?.Length > 4000)
            throw new ValidationException(
                "Message content must not exceed 4000 characters.");

        if (request.ChannelId.HasValue == request.ConversationId.HasValue)
        {
            throw new ValidationException(
                "Exactly one of ChannelId or ConversationId must be specified.");
        }

        var currentUserId = _currentUserService.UserId;

        Channel? channel = null;
        Conversation? conversation = null;

        if (request.ChannelId.HasValue)
        {
            channel = await _spaceRepository.GetChannelByIdAsync(
                request.ChannelId.Value,
                cancellationToken);

            if (channel is null)
                throw new KeyNotFoundException("Channel was not found.");

            if (channel.Type != ChannelType.Text)
                throw new ConflictException(
                    "Attachments can only be sent to text channels.");

            var member = await _spaceRepository.GetMemberAsync(
                channel.SpaceId,
                currentUserId,
                cancellationToken);

            if (member is null)
                throw new ForbiddenAccessException(
                    "You are not a member of this space.");
        }
        else
        {
            conversation = await _conversationRepository.GetByIdForMemberAsync(
                request.ConversationId!.Value,
                currentUserId,
                cancellationToken);

            if (conversation is null)
                throw new KeyNotFoundException("Conversation was not found.");
        }

        if (request.Files.Count == 0 || request.Files.Count > MaxFilesCount)
            throw new ValidationException(
                $"You can upload between 1 and {MaxFilesCount} files.");

        Message? replyToMessage = null;

        if (request.ReplyToMessageId.HasValue)
        {
            replyToMessage = await _messageRepository.GetByIdAsync(
                request.ReplyToMessageId.Value,
                cancellationToken);

            if (replyToMessage is null)
                throw new KeyNotFoundException("Reply message was not found.");

            if (channel is not null &&
                replyToMessage.ChannelId != channel.Id)
            {
                throw new ConflictException(
                    "Reply message must belong to the same channel.");
            }

            if (conversation is not null &&
                replyToMessage.ConversationId != conversation.Id)
            {
                throw new ConflictException(
                    "Reply message must belong to the same conversation.");
            }
        }

        long totalSize = 0;

        foreach (var file in request.Files)
        {
            if (file.Content is null ||
                !file.Content.CanRead ||
                !file.Content.CanSeek)
            {
                throw new ValidationException(
                    $"File stream is invalid: {file.FileName}.");
            }

            file.Content.Position = 0;

            var actualSize = file.Content.Length;

            if (actualSize <= 0)
                throw new ValidationException(
                    "Empty files cannot be uploaded.");

            if (file.SizeBytes != actualSize)
                throw new ValidationException(
                    $"File size does not match its content: {file.FileName}.");

            if (actualSize > MaxTotalSizeBytes - totalSize)
                throw new ValidationException(
                    "Total attachment size must not exceed 150 MB.");

            totalSize += actualSize;

            var safeFileName = NormalizeFileName(file.FileName);
            var extension = Path.GetExtension(safeFileName);

            if (!AllowedFiles.TryGetValue(
                    extension,
                    out var expectedContentType) ||
                !string.Equals(
                    file.ContentType,
                    expectedContentType,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new ValidationException(
                    $"Unsupported file type: {safeFileName}.");
            }

            var isVideo = expectedContentType.StartsWith(
                "video/",
                StringComparison.OrdinalIgnoreCase);

            var maxSize = isVideo
                ? MaxVideoSizeBytes
                : MaxImageSizeBytes;

            if (actualSize > maxSize)
            {
                throw new ValidationException(isVideo
                    ? "Video size must not exceed 100 MB."
                    : "Image size must not exceed 10 MB.");
            }

            if (!await FileSignature.MatchesAsync(
                    file.Content,
                    expectedContentType,
                    cancellationToken))
            {
                throw new ValidationException(
                    $"File content does not match its declared format: {safeFileName}.");
            }

            file.Content.Position = 0;
        }

        var messageId = Guid.NewGuid();
        var createdAtUtc = DateTime.UtcNow;

        var message = channel is not null
            ? new Message(
                messageId,
                channel.Id,
                currentUserId,
                content,
                createdAtUtc,
                request.ReplyToMessageId)
            : Message.CreateForConversation(
                messageId,
                conversation!.Id,
                currentUserId,
                content,
                createdAtUtc,
                request.ReplyToMessageId);

        conversation?.UpdateLastMessageAt(createdAtUtc);

        var storageKeys = new List<string>(request.Files.Count);

        foreach (var file in request.Files)
        {
            var attachmentId = Guid.NewGuid();
            var storageKey = channel is not null
                ? $"attachments/{channel.Id}/{messageId}/{attachmentId}"
                : $"attachments/conversations/{conversation!.Id}/{messageId}/{attachmentId}";

            var attachment = new MessageAttachment(
                attachmentId,
                messageId,
                NormalizeFileName(file.FileName),
                AllowedFiles[Path.GetExtension(NormalizeFileName(file.FileName))],
                file.Content.Length,
                storageKey,
                createdAtUtc);

            message.AddAttachment(attachment);

            storageKeys.Add(storageKey);
        }

        var notifications = await _notificationFactory.CreateAsync(
            message,
            channel?.SpaceId,
            replyToMessage?.SenderId,
            cancellationToken);

        _notificationRepository.AddRange(notifications);

        try
        {
            for (var index = 0; index < request.Files.Count; index++)
            {
                var file = request.Files[index];

                await _objectStorage.UploadAsync(
                    storageKeys[index],
                    file.Content,
                    AllowedFiles[Path.GetExtension(NormalizeFileName(file.FileName))],
                    cancellationToken);
            }

            await _messageRepository.AddAsync(
                message,
                cancellationToken);

            await _context.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            foreach (var storageKey in storageKeys)
            {
                try
                {
                    await _objectStorage.DeleteAsync(
                        storageKey,
                        CancellationToken.None);
                }
                catch
                {
                    // Best-effort cleanup; preserve the original exception.
                }
            }

            throw;
        }

        // Outside the try block: once saved, the uploaded objects must not be cleaned up.
        await _notificationPublisher.PublishChangedAsync(
            notifications.Select(notification => notification.UserId),
            cancellationToken);

        return await MessageResponseMapper.LoadNewMessageAsync(
            _messageRepository,
            messageId,
            cancellationToken);
    }

    private static string NormalizeFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            throw new ValidationException("File name is required.");

        var normalized = fileName.Replace('\\', '/');
        var safeFileName = Path.GetFileName(normalized).Trim();

        if (string.IsNullOrWhiteSpace(safeFileName) ||
            safeFileName is "." or "..")
        {
            throw new ValidationException("Invalid file name.");
        }

        return safeFileName;
    }
}
