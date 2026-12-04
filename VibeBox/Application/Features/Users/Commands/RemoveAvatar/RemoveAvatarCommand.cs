using Application.Features.Users.Queries.GetCurrentUser;
using MediatR;

namespace Application.Features.Users.Commands.RemoveAvatar;

public sealed record RemoveAvatarCommand : IRequest<GetCurrentUserResponse>;
