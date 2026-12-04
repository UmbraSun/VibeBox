using Application.Common.Interfaces;
using Application.Common.Models;
using Application.Features.Spaces.Common;
using MediatR;

namespace Application.Features.Spaces.Queries.GetSpaceMembers;

public sealed class GetSpaceMembersQueryHandler
    : IRequestHandler<GetSpaceMembersQuery, IReadOnlyList<SpaceMemberResponse>>
{
    private readonly ISpaceRepository _spaceRepository;
    private readonly SpaceAccessGuard _spaceAccessGuard;

    public GetSpaceMembersQueryHandler(
        ISpaceRepository spaceRepository,
        SpaceAccessGuard spaceAccessGuard)

    {
        _spaceRepository = spaceRepository;
        _spaceAccessGuard = spaceAccessGuard;
    }

    public async Task<IReadOnlyList<SpaceMemberResponse>> Handle(
        GetSpaceMembersQuery request,
        CancellationToken cancellationToken)
    {
        var space = await _spaceRepository.GetByIdAsync(
            request.SpaceId,
            cancellationToken);

        if (space is null)
            throw new KeyNotFoundException("Space was not found.");

        await _spaceAccessGuard.EnsureMemberAsync(request.SpaceId, cancellationToken);

        var items = await _spaceRepository.GetMembersAsync(
            request.SpaceId,
            cancellationToken);

        return items.Select(SpaceMemberResponse.From).ToList();
    }
}