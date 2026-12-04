using Application.Common.Interfaces;
using Application.Common.Models;
using MediatR;

namespace Application.Features.Spaces.Queries.GetMySpaces;

public sealed class GetMySpacesQueryHandler
    : IRequestHandler<GetMySpacesQuery, IReadOnlyList<SpaceResponse>>
{
    private readonly ISpaceRepository _spaceRepository;
    private readonly ICurrentUserService _currentUserService;

    public GetMySpacesQueryHandler(
        ISpaceRepository spaceRepository,
        ICurrentUserService currentUserService)
    {
        _spaceRepository = spaceRepository;
        _currentUserService = currentUserService;
    }

    public async Task<IReadOnlyList<SpaceResponse>> Handle(
        GetMySpacesQuery request,
        CancellationToken cancellationToken)
    {
        var spaces = await _spaceRepository.GetByUserIdAsync(
            _currentUserService.UserId,
            cancellationToken);

        return spaces.Select(SpaceResponse.From).ToList();
    }
}