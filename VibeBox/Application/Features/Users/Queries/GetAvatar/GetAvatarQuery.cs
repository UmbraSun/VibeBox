using MediatR;

namespace Application.Features.Users.Queries.GetAvatar;

public sealed record GetAvatarQuery(Guid AvatarId) : IRequest<AvatarDownload>;

public sealed record AvatarDownload(Stream Content, string ContentType);
