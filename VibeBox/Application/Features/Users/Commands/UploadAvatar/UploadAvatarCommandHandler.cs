using Application.Common.Files;
using Application.Common.Interfaces;
using Application.Features.Users.Queries.GetCurrentUser;
using Domain.Entities;
using FluentValidation;
using MediatR;

namespace Application.Features.Users.Commands.UploadAvatar;

public sealed class UploadAvatarCommandHandler
    : IRequestHandler<UploadAvatarCommand, GetCurrentUserResponse>
{
    public const long MaxSizeBytes = 2 * 1024 * 1024;

    private static readonly HashSet<string> AllowedContentTypes =
        new(StringComparer.OrdinalIgnoreCase) { "image/png", "image/jpeg", "image/webp" };

    private readonly IUserRepository _userRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IObjectStorageService _objectStorage;
    private readonly IApplicationDbContext _context;

    public UploadAvatarCommandHandler(
        IUserRepository userRepository,
        ICurrentUserService currentUserService,
        IObjectStorageService objectStorage,
        IApplicationDbContext context)
    {
        _userRepository = userRepository;
        _currentUserService = currentUserService;
        _objectStorage = objectStorage;
        _context = context;
    }

    public async Task<GetCurrentUserResponse> Handle(
        UploadAvatarCommand request,
        CancellationToken cancellationToken)
    {
        if (request.Length is <= 0 or > MaxSizeBytes)
            throw new ValidationException("The avatar must be an image of at most 2 MB.");

        var contentType = request.ContentType.ToLowerInvariant();

        if (!AllowedContentTypes.Contains(contentType))
            throw new ValidationException("The avatar must be a PNG, JPEG, or WebP image.");

        if (!await FileSignature.MatchesAsync(request.Content, contentType, cancellationToken))
            throw new ValidationException("The file content does not match its declared image format.");

        var user = await _userRepository.GetByIdAsync(_currentUserService.UserId, cancellationToken)
            ?? throw new UnauthorizedAccessException("User was not found.");

        var previousAvatarId = user.AvatarId;
        var avatarId = Guid.NewGuid();
        var storageKey = User.GetAvatarStorageKey(avatarId);

        await _objectStorage.UploadAsync(storageKey, request.Content, contentType, cancellationToken);

        try
        {
            user.SetAvatar(avatarId, contentType);

            if (previousAvatarId is { } previousId)
            {
                _context.AddStorageDeletionOutboxMessage(
                    new StorageDeletionOutboxMessage(
                        Guid.NewGuid(),
                        User.GetAvatarStorageKey(previousId),
                        DateTime.UtcNow));
            }

            await _context.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            try
            {
                await _objectStorage.DeleteAsync(storageKey, CancellationToken.None);
            }
            catch
            {
                // Best-effort cleanup; preserve the original exception.
            }

            throw;
        }

        return GetCurrentUserResponse.From(user);
    }
}
