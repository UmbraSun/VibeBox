using Application.Common.Exceptions;
using Application.Common.Interfaces;
using Domain.Entities;
using Domain.Enums;

namespace Application.Features.Spaces.Common;

/// <summary>
/// Membership checks for spaces and their channels, shared by every handler that reads or writes them.
/// </summary>
public sealed class SpaceAccessGuard
{
    private readonly ISpaceRepository _spaceRepository;
    private readonly ICurrentUserService _currentUserService;

    public SpaceAccessGuard(
        ISpaceRepository spaceRepository,
        ICurrentUserService currentUserService)
    {
        _spaceRepository = spaceRepository;
        _currentUserService = currentUserService;
    }

    /// <summary>Throws <see cref="ForbiddenAccessException"/> unless the current user is a member of the space.</summary>
    public async Task EnsureMemberAsync(
        Guid spaceId,
        CancellationToken cancellationToken)
    {
        var member = await _spaceRepository.GetMemberAsync(
            spaceId,
            _currentUserService.UserId,
            cancellationToken);

        if (member is null)
            throw new ForbiddenAccessException("You are not a member of this space.");
    }

    /// <summary>Loads a channel (404 if missing) of a space the current user is a member of (403 otherwise).</summary>
    public Task<Channel> GetChannelAsync(
        Guid channelId,
        CancellationToken cancellationToken)
    {
        return GetChannelAsync(channelId, requiredType: null, wrongTypeMessage: null, cancellationToken);
    }

    /// <summary>
    /// Loads a channel of a space the current user is a member of. Checks, in order:
    /// the channel exists (404), it has the required type (409 with <paramref name="wrongTypeMessage"/>), membership (403).
    /// </summary>
    public async Task<Channel> GetChannelAsync(
        Guid channelId,
        ChannelType? requiredType,
        string? wrongTypeMessage,
        CancellationToken cancellationToken)
    {
        var channel = await _spaceRepository.GetChannelByIdAsync(
            channelId,
            cancellationToken)
            ?? throw new KeyNotFoundException("Channel was not found.");

        if (requiredType.HasValue && channel.Type != requiredType.Value)
            throw new ConflictException(wrongTypeMessage ?? "The channel type does not support this operation.");

        await EnsureMemberAsync(channel.SpaceId, cancellationToken);

        return channel;
    }
}
