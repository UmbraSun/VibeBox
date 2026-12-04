using Application.Features.Users.Queries.GetAvatar;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/avatars")]
public sealed class AvatarsController : ControllerBase
{
    private readonly ISender _sender;

    public AvatarsController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// Streams an avatar image. Each upload gets a new id, so the response never changes
    /// and can be cached indefinitely by browsers and proxies.
    /// </summary>
    [HttpGet("{avatarId:guid}")]
    [ResponseCache(Duration = 31536000, Location = ResponseCacheLocation.Any)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(
        Guid avatarId,
        CancellationToken cancellationToken)
    {
        var avatar = await _sender.Send(new GetAvatarQuery(avatarId), cancellationToken);

        return File(avatar.Content, avatar.ContentType);
    }
}
