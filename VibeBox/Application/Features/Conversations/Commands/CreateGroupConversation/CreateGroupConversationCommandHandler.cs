using Application.Common.Exceptions;
using Application.Common.Interfaces;
using Domain.Entities;
using MediatR;

namespace Application.Features.Conversations.Commands.CreateGroupConversation;

public sealed class CreateGroupConversationCommandHandler
    : IRequestHandler<CreateGroupConversationCommand, Guid>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly IConversationRepository _conversationRepository;
    private readonly IUserRepository _userRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly INotificationRepository _notificationRepository;
    private readonly IUserNotificationPublisher _notificationPublisher;
    private readonly IRealtimeEventPublisher _realtimePublisher;

    public CreateGroupConversationCommandHandler(
        IApplicationDbContext dbContext,
        IConversationRepository conversationRepository,
        IUserRepository userRepository,
        ICurrentUserService currentUserService,
        INotificationRepository notificationRepository,
        IUserNotificationPublisher notificationPublisher,
        IRealtimeEventPublisher realtimePublisher)
    {
        _dbContext = dbContext;
        _conversationRepository = conversationRepository;
        _userRepository = userRepository;
        _currentUserService = currentUserService;
        _notificationRepository = notificationRepository;
        _notificationPublisher = notificationPublisher;
        _realtimePublisher = realtimePublisher;
    }

    public async Task<Guid> Handle(
        CreateGroupConversationCommand request,
        CancellationToken cancellationToken)
    {
        var currentUserId = _currentUserService.UserId;

        if (string.IsNullOrWhiteSpace(request.Name))
            throw new ConflictException("A group name is required.");

        var name = request.Name.Trim();

        if (name.Length > 200)
            throw new ConflictException("The group name cannot exceed 200 characters.");

        if (request.UserIds.Count < 2)
            throw new ConflictException(
                "A group conversation requires at least two other participants.");

        if (request.UserIds.Distinct().Count() != request.UserIds.Count)
            throw new ConflictException(
                "The participant list contains duplicate users.");

        if (request.UserIds.Contains(currentUserId))
            throw new ConflictException(
                "You cannot add yourself to the participant list.");

        foreach (var userId in request.UserIds)
        {
            var user = await _userRepository.GetByIdAsync(
                userId,
                cancellationToken);

            if (user is null)
                throw new KeyNotFoundException($"User '{userId}' was not found.");
        }

        var now = DateTime.UtcNow;

        var conversation = Conversation.CreateGroup(
            Guid.NewGuid(),
            name,
            now);

        conversation.AddMember(new ConversationMember(
            conversation.Id,
            currentUserId,
            now));

        foreach (var userId in request.UserIds)
        {
            conversation.AddMember(new ConversationMember(
                conversation.Id,
                userId,
                now));
        }

        _notificationRepository.AddRange(request.UserIds.Select(userId =>
            Notification.AddedToConversation(
                userId,
                currentUserId,
                conversation.Id,
                now)));

        await _conversationRepository.AddAsync(conversation, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        await _notificationPublisher.PublishChangedAsync(
            request.UserIds,
            cancellationToken);

        await _realtimePublisher.ConversationUpdatedAsync(conversation.Id, cancellationToken);

        return conversation.Id;
    }
}