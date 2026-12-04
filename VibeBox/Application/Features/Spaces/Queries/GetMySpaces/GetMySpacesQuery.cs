using Application.Common.Models;
using MediatR;

namespace Application.Features.Spaces.Queries.GetMySpaces;

public sealed record GetMySpacesQuery : IRequest<IReadOnlyList<SpaceResponse>>;