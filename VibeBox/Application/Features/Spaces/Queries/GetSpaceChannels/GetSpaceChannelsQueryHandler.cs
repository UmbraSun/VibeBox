using Application.Common.Interfaces;
using Application.Common.Models;
using Application.Features.Spaces.Common;
using MediatR;

namespace Application.Features.Spaces.Queries.GetSpaceChannels;

public sealed class GetSpaceChannelsQueryHandler
    : IRequestHandler<GetSpaceChannelsQuery, IReadOnlyList<ChannelResponse>>
{
    private readonly ISpaceRepository _spaceRepository;
    private readonly SpaceAccessGuard _spaceAccessGuard;

    public GetSpaceChannelsQueryHandler(
        ISpaceRepository spaceRepository,
        SpaceAccessGuard spaceAccessGuard)

    {
        _spaceRepository = spaceRepository;
        _spaceAccessGuard = spaceAccessGuard;
    }

    public async Task<IReadOnlyList<ChannelResponse>> Handle(
        GetSpaceChannelsQuery request,
        CancellationToken cancellationToken)
    {
        var space = await _spaceRepository.GetByIdAsync(
            request.SpaceId,
            cancellationToken);

        if (space is null)
            throw new KeyNotFoundException("Space was not found.");

        await _spaceAccessGuard.EnsureMemberAsync(request.SpaceId, cancellationToken);

        var items = await _spaceRepository.GetChannelsAsync(
            request.SpaceId,
            cancellationToken);

        return items.Select(ChannelResponse.From).ToList();
    }
}