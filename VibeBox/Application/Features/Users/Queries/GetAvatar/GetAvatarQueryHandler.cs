using Application.Common.Interfaces;
using Domain.Entities;
using MediatR;

namespace Application.Features.Users.Queries.GetAvatar;

/// <summary>
/// Avatars are readable without authentication: browsers load them through plain image URLs,
/// and the avatar id is an unguessable value that changes on every upload.
/// </summary>
public sealed class GetAvatarQueryHandler : IRequestHandler<GetAvatarQuery, AvatarDownload>
{
    private readonly IUserRepository _userRepository;
    private readonly IObjectStorageService _objectStorage;

    public GetAvatarQueryHandler(
        IUserRepository userRepository,
        IObjectStorageService objectStorage)
    {
        _userRepository = userRepository;
        _objectStorage = objectStorage;
    }

    public async Task<AvatarDownload> Handle(
        GetAvatarQuery request,
        CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByAvatarIdAsync(request.AvatarId, cancellationToken);

        if (user?.AvatarContentType is null)
            throw new KeyNotFoundException("Avatar was not found.");

        var content = await _objectStorage.DownloadAsync(
            User.GetAvatarStorageKey(request.AvatarId),
            cancellationToken)
            ?? throw new KeyNotFoundException("Avatar was not found.");

        return new AvatarDownload(content, user.AvatarContentType);
    }
}
