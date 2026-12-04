using Domain.Entities;

namespace Application.Common.Models;

public sealed record SpaceMemberResponse(
    Guid UserId,
    string Email,
    string DisplayName,
    Guid? AvatarId,
    string Role,
    DateTime JoinedAtUtc)
{
    /// <summary>Maps a member loaded together with its user.</summary>
    public static SpaceMemberResponse From(SpaceMember member) =>
        new(
            member.UserId,
            member.User.Email,
            member.User.DisplayName,
            member.User.AvatarId,
            member.Role.ToString(),
            member.JoinedAtUtc);
}
