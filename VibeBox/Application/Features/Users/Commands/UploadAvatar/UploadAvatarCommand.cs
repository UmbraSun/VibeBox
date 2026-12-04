using Application.Features.Users.Queries.GetCurrentUser;
using MediatR;

namespace Application.Features.Users.Commands.UploadAvatar;

/// <param name="Content">A seekable stream; its signature is checked before upload.</param>
public sealed record UploadAvatarCommand(
    Stream Content,
    string ContentType,
    long Length) : IRequest<GetCurrentUserResponse>;
