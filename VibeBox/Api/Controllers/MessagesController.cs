using Api.Contracts.Messages;
using Api.Extensions;
using Api.Hubs;
using Application.Common.Interfaces;
using Application.Common.Models;
using Application.Features.Messages.Commands.DeleteMessage;
using Application.Features.Messages.Commands.EditMessage;
using Application.Features.Messages.Commands.SendMessage;
using Application.Features.Messages.Commands.ToggleMessageReaction;
using Application.Features.Messages.Commands.UploadMessageAttachment;
using Application.Features.Messages.Queries.GetChannelMessages;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;

namespace Api.Controllers;

/// <summary>
/// Controller for handling message-related operations, including sending messages and retrieving message history for a specific channel.
/// </summary>
[ApiController]
[Route("api/channels/{channelId:guid}/messages")]
[Authorize]
public sealed class MessagesController : ControllerBase
{
    private readonly ISender _sender;
    private readonly ICurrentUserService _currentUserService;
    private readonly IHubContext<MessageHub> _messageHub;

    public MessagesController(
        ISender sender,
        ICurrentUserService currentUserService,
        IHubContext<MessageHub> messageHub)
    {
        _sender = sender;
        _currentUserService = currentUserService;
        _messageHub = messageHub;
    }

    /// <summary>
    /// Sends a message to the specified channel. The request body must contain the message content. Returns the ID of the newly created message upon success.
    /// </summary>
    /// <param name="channelId"></param>
    /// <param name="request"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Send(
        Guid channelId,
        [FromBody] SendMessageRequest request,
        CancellationToken cancellationToken)
    {
        var message = await _sender.Send(
            new SendMessageCommand(
                channelId,
                request.Content,
                request.ReplyToMessageId),
            cancellationToken);

        await _messageHub.Clients
            .Group(MessageHub.GetChannelGroupName(channelId))
            .SendAsync("MessageCreated", new { message.Id, ChannelId = channelId, Message = message }, cancellationToken);

        return StatusCode(StatusCodes.Status201Created, new { message.Id });
    }

    /// <summary>
    /// Retrieves the message history for the specified channel. Supports optional query parameters to filter messages before a specific message ID and limit the number of messages returned. Returns a list of messages in the response.
    /// </summary>
    /// <param name="channelId"></param>
    /// <param name="beforeMessageId"></param>
    /// <param name="limit"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<MessageResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<MessageResponse>>> GetHistory(
        Guid channelId,
        [FromQuery] Guid? beforeMessageId,
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var messages = await _sender.Send(
            new GetChannelMessagesQuery(channelId, beforeMessageId, limit),
            cancellationToken);

        return Ok(messages);
    }
        
    /// <summary>
    /// Uploads an attachment to the specified channel.
    /// </summary>
    /// <param name="channelId">The unique identifier of the channel.</param>
    /// <param name="file">The file to upload as an attachment.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A result indicating the outcome of the upload operation.</returns>
    [HttpPost("attachments")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(160 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 160 * 1024 * 1024)]
    [EnableRateLimiting(RateLimitPolicies.Uploads)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UploadAttachment(
        Guid channelId,
        [FromForm] List<IFormFile> files,
        [FromForm] string? content,
        [FromForm] Guid? replyToMessageId,
        CancellationToken cancellationToken)
    {
        var uploads = new List<UploadMessageAttachmentFile>(files.Count);
        var streams = new List<Stream>(files.Count);

        try
        {
            foreach (var file in files)
            {
                var stream = file.OpenReadStream();
                streams.Add(stream);

                uploads.Add(new UploadMessageAttachmentFile(
                    file.FileName,
                    file.ContentType,
                    file.Length,
                    stream));
            }

            var message = await _sender.Send(
                new UploadMessageAttachmentCommand(
                    channelId,
                    null,
                    content,
                    replyToMessageId,
                    uploads),
                cancellationToken);

            await _messageHub.Clients
                .Group(MessageHub.GetChannelGroupName(channelId))
                .SendAsync(
                    "MessageCreated",
                    new { message.Id, ChannelId = channelId, Message = message },
                    cancellationToken);

            return StatusCode(StatusCodes.Status201Created, new { message.Id });
        }
        finally
        {
            foreach (var stream in streams)
                await stream.DisposeAsync();
        }
    }

    /// <summary>
    /// Deletes a message from the specified channel. Returns a 204 No Content response upon successful deletion. If the message does not exist or the user is not authorized to delete it, appropriate error responses will be returned.
    /// </summary>
    /// <param name="channelId">The ID of the channel from which to delete the message.</param>
    /// <param name="messageId">The ID of the message to delete.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns></returns>
    [HttpDelete("{messageId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(
        Guid channelId,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        await _sender.Send(
            new DeleteMessageCommand(channelId, null, messageId),
            cancellationToken);

        await _messageHub.Clients
            .Group(MessageHub.GetChannelGroupName(channelId))
            .SendAsync(
                "MessageDeleted",
                new { Id = messageId, ChannelId = channelId },
                cancellationToken);

        return NoContent();
    }

    /// <summary>
    /// Edits the text of the current user's message in the specified channel and broadcasts the change.
    /// </summary>
    /// <param name="channelId">The ID of the channel containing the message.</param>
    /// <param name="messageId">The ID of the message to edit.</param>
    /// <param name="request">The request containing the new message content.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated message content and edit timestamp.</returns>
    [HttpPatch("{messageId:guid}")]
    [ProducesResponseType(typeof(EditedMessageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EditedMessageResponse>> Edit(
        Guid channelId,
        Guid messageId,
        [FromBody] EditMessageRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new EditMessageCommand(channelId, null, messageId, request.Content),
            cancellationToken);

        await _messageHub.Clients
            .Group(MessageHub.GetChannelGroupName(channelId))
            .SendAsync(
                "MessageUpdated",
                new
                {
                    result.Id,
                    ChannelId = channelId,
                    result.Content,
                    result.UpdatedAtUtc
                },
                cancellationToken);

        return Ok(result);
    }

    /// <summary>
    /// Toggles the authenticated user's reaction to a message and broadcasts the change to the channel.
    /// </summary>
    /// <param name="channelId">The identifier of the channel containing the message.</param>
    /// <param name="messageId">The identifier of the message whose reaction is toggled.</param>
    /// <param name="request">The request containing the reaction emoji.</param>
    /// <param name="cancellationToken">A token that can be used to cancel the operation.</param>
    /// <returns>An HTTP 200 response containing whether the reaction was added.</returns>
    [HttpPost("{messageId:guid}/reactions")]
    public async Task<IActionResult> ToggleReaction(
        Guid channelId,
        Guid messageId,
        [FromBody] ToggleMessageReactionRequest request,
        CancellationToken cancellationToken)
    {
        var added = await _sender.Send(
            new ToggleMessageReactionCommand(
                channelId,
                null,
                messageId,
                request.Emoji),
            cancellationToken);

        await _messageHub.Clients
            .Group(MessageHub.GetChannelGroupName(channelId))
            .SendAsync(
                "MessageReactionChanged",
                new
                {
                    MessageId = messageId,
                    ChannelId = channelId,
                    Emoji = request.Emoji,
                    UserId = _currentUserService.UserId,
                    Added = added
                },
                cancellationToken);

        return Ok(new { added });
    }
}