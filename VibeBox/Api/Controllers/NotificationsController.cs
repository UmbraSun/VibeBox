using Application.Common.Models;
using Application.Features.Notifications.Commands.MarkNotificationsAsRead;
using Application.Features.Notifications.Queries.GetNotifications;
using Application.Features.Notifications.Queries.GetUnreadNotificationCount;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

/// <summary>
/// Notifications of the current user. Changes are announced through the "NotificationsChanged" SignalR event.
/// </summary>
[ApiController]
[Authorize]
[Route("api/notifications")]
public sealed class NotificationsController : ControllerBase
{
    private readonly ISender _sender;

    public NotificationsController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// Gets the current user's notifications, newest first.
    /// </summary>
    /// <param name="beforeNotificationId">Returns only notifications older than this one (for paging).</param>
    /// <param name="limit">The maximum number of notifications to return (1–50).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<NotificationResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<NotificationResponse>>> Get(
        [FromQuery] Guid? beforeNotificationId,
        [FromQuery] int limit = 20,
        CancellationToken cancellationToken = default)
    {
        var notifications = await _sender.Send(
            new GetNotificationsQuery(beforeNotificationId, limit),
            cancellationToken);

        return Ok(notifications);
    }

    /// <summary>
    /// Gets the number of unread notifications of the current user.
    /// </summary>
    [HttpGet("unread-count")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUnreadCount(
        CancellationToken cancellationToken)
    {
        var count = await _sender.Send(
            new GetUnreadNotificationCountQuery(),
            cancellationToken);

        return Ok(new { count });
    }

    /// <summary>
    /// Marks a notification of the current user as read.
    /// </summary>
    [HttpPatch("{notificationId:guid}/read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> MarkAsRead(
        Guid notificationId,
        CancellationToken cancellationToken)
    {
        await _sender.Send(
            new MarkNotificationsAsReadCommand(notificationId),
            cancellationToken);

        return NoContent();
    }

    /// <summary>
    /// Marks all notifications of the current user as read.
    /// </summary>
    [HttpPatch("read-all")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> MarkAllAsRead(
        CancellationToken cancellationToken)
    {
        await _sender.Send(
            new MarkNotificationsAsReadCommand(null),
            cancellationToken);

        return NoContent();
    }
}
