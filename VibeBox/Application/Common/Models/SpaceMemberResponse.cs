namespace Application.Common.Models;

public sealed record SpaceMemberResponse(
    Guid UserId,
    string Email,
    string DisplayName,
    Guid? AvatarId,
    string Role,
    DateTime JoinedAtUtc);