using Application.Common.Interfaces;
using Application.Features.Users.Queries.GetCurrentUser;
using Domain.Entities;
using MediatR;

namespace Application.Features.Users.Commands.RemoveAvatar;

public sealed class RemoveAvatarCommandHandler
    : IRequestHandler<RemoveAvatarCommand, GetCurrentUserResponse>
{
    private readonly IUserRepository _userRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IApplicationDbContext _context;

    public RemoveAvatarCommandHandler(
        IUserRepository userRepository,
        ICurrentUserService currentUserService,
        IApplicationDbContext context)
    {
        _userRepository = userRepository;
        _currentUserService = currentUserService;
        _context = context;
    }

    public async Task<GetCurrentUserResponse> Handle(
        RemoveAvatarCommand request,
        CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(_currentUserService.UserId, cancellationToken)
            ?? throw new UnauthorizedAccessException("User was not found.");

        if (user.AvatarId is { } avatarId)
        {
            _context.AddStorageDeletionOutboxMessage(
                new StorageDeletionOutboxMessage(
                    Guid.NewGuid(),
                    User.GetAvatarStorageKey(avatarId),
                    DateTime.UtcNow));

            user.RemoveAvatar();

            await _context.SaveChangesAsync(cancellationToken);
        }

        return GetCurrentUserResponse.From(user);
    }
}
