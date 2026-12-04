using Application.Features.Users.Commands.Login;
using MediatR;

namespace Application.Features.Users.Commands.ChangePassword;

/// <summary>
/// Changes the current user's password and signs out their other sessions.
/// Returns fresh tokens so the calling session continues.
/// </summary>
public sealed record ChangePasswordCommand(
    string CurrentPassword,
    string NewPassword) : IRequest<LoginResponse>;
