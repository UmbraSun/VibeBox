using Domain.Entities;

namespace Application.Common.Models;

public sealed record SpaceResponse(
    Guid Id,
    string Name,
    Guid OwnerId,
    DateTime CreatedAtUtc)
{
    public static SpaceResponse From(Space space) =>
        new(space.Id, space.Name, space.OwnerId, space.CreatedAtUtc);
}
