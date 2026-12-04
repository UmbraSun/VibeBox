using Api.Contracts.Conversations;
using Api.Extensions;
using Api.Services;
using Api.Contracts.Messages;
using Api.Hubs;
using Application.Common.Interfaces;
using Application.Common.Models;
using Application.Features.Conversations.Commands.AddConversationMembers;
using Application.Features.Conversations.Commands.CreateDirectConversation;
using Application.Features.Conversations.Commands.CreateGroupConversation;
using Application.Features.Conversations.Commands.LeaveConversation;
using Application.Features.Conversations.Commands.MarkConversationAsRead;
using Application.Features.Conversations.Commands.RemoveConversationMember;
using Application.Features.Conversations.Commands.RenameConversation;
using Application.Features.Conversations.Commands.SendConversationMessage;
using Application.Features.Conversations.Queries.GetConversationDetails;
using Application.Features.Conversations.Queries.GetConversationMessages;
using Application.Features.Conversations.Queries.GetMyConversations;
using Application.Features.Messages.Commands.DeleteMessage;
using Application.Features.Messages.Commands.EditMessage;
using Application.Features.Messages.Commands.ToggleMessageReaction;
using Application.Features.Messages.Commands.UploadMessageAttachment;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;

namespace Api.Controllers;

/// <summary>
/// Controller for managing conversations.
/// </summary>
[ApiController]
[Authorize]
[Route("api/conversations")]
public sealed class ConversationsController : ControllerBase
{
    private readonly ISender _sender;
    private readonly IHubContext<MessageHub> _messageHub;
    private readonly IConversationRepository _conversationRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly MessageHubGroupEvictor _groupEvictor;

    public ConversationsController(
        ISender sender,
        IHubContext<MessageHub> messageHub,
        IConversationRepository conversationRepository,
        ICurrentUserService currentUserService,
        MessageHubGroupEvictor groupEvictor)
    {
        _groupEvictor = groupEvictor;
        _sender = sender;
        _messageHub = messageHub;
        _conversationRepository = conversationRepository;
        _currentUserService = currentUserService;
    }

    /// <summary>
    /// Creates a direct conversation between the current user and the specified user.
    /// </summary>
    /// <param name="request">The request containing the target user ID.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The ID of the created conversation.</returns>
    [HttpPost("direct")]
    public async Task<IActionResult> CreateDirect(
        [FromBody] CreateDirectConversationRequest request,
        CancellationToken cancellationToken)
    {
        var conversationId = await _sender.Send(
            new CreateDirectConversationCommand(request.UserId),
            cancellationToken);

        return Ok(new { id = conversationId });
    }

    /// <summary>
    /// Gets the list of conversations for the current user.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The list of conversations.</returns>
    [HttpGet]
    public async Task<IActionResult> GetMyConversations(
        CancellationToken cancellationToken)
    {
        var conversations = await _sender.Send(
            new GetMyConversationsQuery(),
            cancellationToken);

        return Ok(conversations);
    }

    /// <summary>
    /// Gets the messages for a specific conversation, optionally filtering by a message ID and limiting the number of messages returned.
    /// </summary>
    /// <param name="conversationId">The ID of the conversation for which to retrieve messages.</param>
    /// <param name="beforeMessageId">The ID of the message before which to filter results.</param>
    /// <param name="limit">The maximum number of messages to return.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The list of messages.</returns>
    [HttpGet("{conversationId:guid}/messages")]
    public async Task<IActionResult> GetMessages(
        Guid conversationId,
        [FromQuery] Guid? beforeMessageId,
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var messages = await _sender.Send(
            new GetConversationMessagesQuery(
                conversationId,
                beforeMessageId,
                limit),
            cancellationToken);

        return Ok(messages);
    }

    /// <summary>
    /// Sends a message in a specific conversation.
    /// </summary>
    /// <param name="conversationId">The ID of the conversation in which to send the message.</param>
    /// <param name="request">The request containing the message content.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The ID of the sent message.</returns>
    [HttpPost("{conversationId:guid}/messages")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SendMessage(
        Guid conversationId,
        [FromBody] SendConversationMessageRequest request,
        CancellationToken cancellationToken)
    {
        var message = await _sender.Send(
            new SendConversationMessageCommand(
                conversationId,
                request.Content,
                request.ReplyToMessageId),
            cancellationToken);

        await _messageHub.Clients
            .Group(MessageHub.GetConversationGroupName(conversationId))
            .SendAsync(
                "MessageCreated",
                new { message.Id, ConversationId = conversationId, Message = message },
                cancellationToken);

        await NotifyConversationUpdatedAsync(
            conversationId,
            cancellationToken);

        return StatusCode(StatusCodes.Status201Created, new { message.Id });
    }

    /// <summary>
    /// Uploads one or more attachments to a specific conversation. The request must be a multipart/form-data request containing the files and optional content. Returns the ID of the newly created message with attachments upon success.
    /// </summary>
    /// <param name="conversationId">The ID of the conversation to which to upload attachments.</param>
    /// <param name="files">The files to upload as attachments.</param>
    /// <param name="content">The content of the message (optional).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The ID of the newly created message with attachments.</returns>
    [HttpPost("{conversationId:guid}/messages/attachments")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(160 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 160 * 1024 * 1024)]
    [EnableRateLimiting(RateLimitPolicies.Uploads)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UploadMessageAttachments(
        Guid conversationId,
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
                    null,
                    conversationId,
                    content,
                    replyToMessageId,
                    uploads),
                cancellationToken);

            await _messageHub.Clients
                .Group(MessageHub.GetConversationGroupName(conversationId))
                .SendAsync(
                    "MessageCreated",
                    new { message.Id, ConversationId = conversationId, Message = message },
                    cancellationToken);

            await NotifyConversationUpdatedAsync(
                conversationId,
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
    /// Deletes a specific message from a conversation. The message will be removed for all participants in the conversation. Returns a 204 No Content response upon successful deletion.
    /// </summary>
    /// <param name="conversationId">The ID of the conversation from which to delete the message.</param>
    /// <param name="messageId">The ID of the message to delete.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns></returns>
    [HttpDelete("{conversationId:guid}/messages/{messageId:guid}")]
    public async Task<IActionResult> DeleteMessage(
        Guid conversationId,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        await _sender.Send(
            new DeleteMessageCommand(null, conversationId, messageId),
            cancellationToken);

        await _messageHub.Clients
            .Group(MessageHub.GetConversationGroupName(conversationId))
            .SendAsync(
                "MessageDeleted",
                new
                {
                    Id = messageId,
                    ConversationId = conversationId
                },
                cancellationToken);

        await NotifyConversationUpdatedAsync(
            conversationId,
            cancellationToken);

        return NoContent();
    }

    /// <summary>
    /// Edits the text of the current user's message in a conversation and broadcasts the change to its members.
    /// </summary>
    /// <param name="conversationId">The ID of the conversation containing the message.</param>
    /// <param name="messageId">The ID of the message to edit.</param>
    /// <param name="request">The request containing the new message content.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated message content and edit timestamp.</returns>
    [HttpPatch("{conversationId:guid}/messages/{messageId:guid}")]
    [ProducesResponseType(typeof(EditedMessageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EditedMessageResponse>> EditMessage(
        Guid conversationId,
        Guid messageId,
        [FromBody] EditMessageRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new EditMessageCommand(null, conversationId, messageId, request.Content),
            cancellationToken);

        await _messageHub.Clients
            .Group(MessageHub.GetConversationGroupName(conversationId))
            .SendAsync(
                "MessageUpdated",
                new
                {
                    result.Id,
                    ConversationId = conversationId,
                    result.Content,
                    result.UpdatedAtUtc
                },
                cancellationToken);

        // The conversation list shows the last message preview, which may be the edited one.
        await NotifyConversationUpdatedAsync(
            conversationId,
            cancellationToken);

        return Ok(result);
    }

    /// <summary>
    /// Creates a group conversation with the specified name and participants. The current user will be automatically added as a member of the group. Returns the ID of the created group conversation upon success.
    /// </summary>
    /// <param name="request">Request</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns></returns>
    [HttpPost("group")]
    public async Task<IActionResult> CreateGroup(
        [FromBody] CreateGroupConversationRequest request,
        CancellationToken cancellationToken)
    {
        var conversationId = await _sender.Send(
            new CreateGroupConversationCommand(request.Name, request.UserIds),
            cancellationToken);

        await NotifyConversationUpdatedAsync(conversationId, cancellationToken);

        return StatusCode(StatusCodes.Status201Created, new { id = conversationId });
    }

    /// <summary>
    /// Gets the details of a specific conversation, including its members and their join dates. Returns a 404 Not Found response if the conversation does not exist or the current user is not a member of the conversation.
    /// </summary>
    /// <param name="conversationId">Conversation identificator</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns></returns>
    [HttpGet("{conversationId:guid}")]
    public async Task<IActionResult> GetConversationDetails(
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new GetConversationDetailsQuery(conversationId),
            cancellationToken);

        return Ok(result);
    }

    /// <summary>
    /// Adds one or more members to a specific group conversation. The current user must be a member of the conversation to add new members. Returns a 204 No Content response upon successful addition of members. If the conversation does not exist, is not a group conversation, or if any of the specified users are already members, appropriate error responses will be returned.
    /// </summary>
    /// <param name="conversationId">Conversation identificator</param>
    /// <param name="request">Request</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns></returns>
    [HttpPost("{conversationId:guid}/members")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AddMembers(
        Guid conversationId,
        [FromBody] AddConversationMembersRequest request,
        CancellationToken cancellationToken)
    {
        await _sender.Send(
            new AddConversationMembersCommand(conversationId, request.UserIds),
            cancellationToken);

        await NotifyConversationUpdatedAsync(conversationId, cancellationToken);

        return NoContent();
    }

    /// <summary>
    /// Removes a member from a specific conversation. The current user must be a member of the conversation to remove another member. Returns a 204 No Content response upon successful removal of the member. If the conversation does not exist, or if the specified user is not a member of the conversation, appropriate error responses will be returned.
    /// </summary>
    /// <param name="conversationId">Conversation identifier</param>
    /// <param name="userId">User identifier</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns></returns>
    [HttpDelete("{conversationId:guid}/members/{userId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RemoveMember(
        Guid conversationId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var removedUserId = await _sender.Send(
            new RemoveConversationMemberCommand(conversationId, userId),
            cancellationToken);

        await _groupEvictor.EvictFromConversationAsync(
            removedUserId,
            conversationId,
            cancellationToken);

        await NotifyConversationUpdatedAsync(conversationId, cancellationToken);

        await _messageHub.Clients
            .Group(MessageHub.GetUserGroupName(removedUserId))
            .SendAsync(
                "ConversationUpdated",
                new { ConversationId = conversationId },
                cancellationToken);

        return NoContent();
    }

    /// <summary>
    /// Leave the group
    /// </summary>
    /// <param name="conversationId">Conversation identificator</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns></returns>
    [HttpDelete("{conversationId:guid}/members/me")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> LeaveConversation(
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var userId = await _sender.Send(
            new LeaveConversationCommand(conversationId),
            cancellationToken);

        await _groupEvictor.EvictFromConversationAsync(
            userId,
            conversationId,
            cancellationToken);

        await NotifyConversationUpdatedAsync(conversationId, cancellationToken);

        await _messageHub.Clients
            .Group(MessageHub.GetUserGroupName(userId))
            .SendAsync(
                "ConversationUpdated",
                new { ConversationId = conversationId },
                cancellationToken);

        return NoContent();
    }

    /// <summary>
    /// Rename conversation
    /// </summary>
    /// <param name="conversationId">Conversation identificator</param>
    /// <param name="request">Request</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns></returns>
    [HttpPatch("{conversationId:guid}/name")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RenameConversation(
        Guid conversationId,
        [FromBody] RenameConversationRequest request,
        CancellationToken cancellationToken)
    {
        await _sender.Send(
            new RenameConversationCommand(conversationId, request.Name),
            cancellationToken);

        await NotifyConversationUpdatedAsync(conversationId, cancellationToken);

        return NoContent();
    }

    /// <summary>
    /// Marks a specific conversation as read for the current user. This updates the last read timestamp for the user in the conversation. Returns a 204 No Content response upon successful marking of the conversation as read. If the conversation does not exist or the current user is not a member of the conversation, appropriate error responses will be returned.
    /// </summary>
    /// <param name="conversationId">Conversation identificator</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns></returns>
    [HttpPatch("{conversationId:guid}/read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkAsRead(
        Guid conversationId,
        [FromBody] MarkConversationAsReadRequest request,
        CancellationToken cancellationToken)
    {
        await _sender.Send(
            new MarkConversationAsReadCommand(
                conversationId,
                request.ReadAtUtc),
            cancellationToken);

        return NoContent();
    }
    
    /// <summary>
    /// Toggles the specified reaction on a message and broadcasts the change to the conversation.
    /// </summary>
    /// <param name="conversationId">The identifier of the conversation containing the message.</param>
    /// <param name="messageId">The identifier of the message whose reaction to toggle.</param>
    /// <param name="request">The request containing the reaction emoji.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>An action result containing whether the reaction was added.</returns>
    [HttpPost("{conversationId:guid}/messages/{messageId:guid}/reactions")]
    public async Task<IActionResult> ToggleReaction(
        Guid conversationId,
        Guid messageId,
        [FromBody] ToggleMessageReactionRequest request,
        CancellationToken cancellationToken)
    {
        var added = await _sender.Send(
            new ToggleMessageReactionCommand(
                null,
                conversationId,
                messageId,
                request.Emoji),
            cancellationToken);

        await _messageHub.Clients
            .Group(MessageHub.GetConversationGroupName(conversationId))
            .SendAsync(
                "MessageReactionChanged",
                new
                {
                    MessageId = messageId,
                    ConversationId = conversationId,
                    Emoji = request.Emoji,
                    UserId = _currentUserService.UserId,
                    Added = added
                },
                cancellationToken);

        return Ok(new { added });
    }

    private async Task NotifyConversationUpdatedAsync(
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var memberIds = await _conversationRepository.GetMemberIdsAsync(
            conversationId,
            cancellationToken);

        var groups = memberIds
            .Select(MessageHub.GetUserGroupName)
            .ToList();

        if (groups.Count == 0)
            return;

        await _messageHub.Clients
            .Groups(groups)
            .SendAsync(
                "ConversationUpdated",
                new { ConversationId = conversationId },
                cancellationToken);
    }
}