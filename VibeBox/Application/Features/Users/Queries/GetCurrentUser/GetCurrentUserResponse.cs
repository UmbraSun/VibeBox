using Domain.Entities;

namespace Application.Features.Users.Queries.GetCurrentUser;

public sealed record GetCurrentUserResponse(
    Guid Id,
    string Email,
    string DisplayName,
    Guid? AvatarId,
    DateTime CreatedAtUtc)
{
    public static GetCurrentUserResponse From(User user) => new(
        user.Id,
        user.Email,
        user.DisplayName,
        user.AvatarId,
        user.CreatedAtUtc);
}