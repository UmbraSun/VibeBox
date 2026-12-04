using Api.Contracts;
using Api.Extensions;
using Application.Common.Models;
using Application.Features.Users.Commands.ChangePassword;
using Application.Features.Users.Commands.Login;
using Application.Features.Users.Commands.RemoveAvatar;
using Application.Features.Users.Commands.UpdateProfile;
using Application.Features.Users.Commands.UploadAvatar;
using Application.Features.Users.Queries.GetCurrentUser;
using Application.Features.Users.Queries.SearchUsers;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Api.Controllers;

[ApiController]
[Authorize]
[Route("api/users")]
public sealed class UsersController : ControllerBase
{
    private readonly ISender _sender;

    public UsersController(ISender sender)
    {
        _sender = sender;
    }

    [HttpGet("me")]
    public async Task<ActionResult<GetCurrentUserResponse>> GetCurrentUser(
        CancellationToken cancellationToken)
    {
        var response = await _sender.Send(new GetCurrentUserQuery(), cancellationToken);

        return Ok(response);
    }

    [HttpPut("me/profile")]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<GetCurrentUserResponse>> UpdateProfile(
        [FromBody] UpdateProfileRequest request,
        CancellationToken cancellationToken)
    {
        var response = await _sender.Send(
            new UpdateProfileCommand(request.DisplayName),
            cancellationToken);

        return Ok(response);
    }

    /// <summary>
    /// Changes the password, revokes every other session's refresh token,
    /// and returns new tokens for the calling session.
    /// </summary>
    [HttpPut("me/password")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<LoginResponse>> ChangePassword(
        [FromBody] ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        var response = await _sender.Send(
            new ChangePasswordCommand(request.CurrentPassword, request.NewPassword),
            cancellationToken);

        return Ok(response);
    }

    [HttpPut("me/avatar")]
    [RequestSizeLimit(UploadAvatarCommandHandler.MaxSizeBytes + 64 * 1024)]
    [EnableRateLimiting(RateLimitPolicies.Uploads)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<GetCurrentUserResponse>> UploadAvatar(
        IFormFile file,
        CancellationToken cancellationToken)
    {
        await using var content = file.OpenReadStream();

        var response = await _sender.Send(
            new UploadAvatarCommand(content, file.ContentType, file.Length),
            cancellationToken);

        return Ok(response);
    }

    [HttpDelete("me/avatar")]
    public async Task<ActionResult<GetCurrentUserResponse>> RemoveAvatar(
        CancellationToken cancellationToken)
    {
        var response = await _sender.Send(new RemoveAvatarCommand(), cancellationToken);

        return Ok(response);
    }

    /// <summary>Finds users whose email or display name contains the given text.</summary>
    [HttpGet("search")]
    public async Task<ActionResult<IReadOnlyList<SearchUsersResponse>>> Search(
        [FromQuery] string email,
        CancellationToken cancellationToken)
    {
        var response = await _sender.Send(
            new SearchUsersQuery(email),
            cancellationToken);

        return Ok(response);
    }
}
