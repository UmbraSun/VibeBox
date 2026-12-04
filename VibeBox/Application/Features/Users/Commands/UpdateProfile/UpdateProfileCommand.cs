using Application.Features.Users.Queries.GetCurrentUser;
using MediatR;

namespace Application.Features.Users.Commands.UpdateProfile;

public sealed record UpdateProfileCommand(string DisplayName) : IRequest<GetCurrentUserResponse>;
