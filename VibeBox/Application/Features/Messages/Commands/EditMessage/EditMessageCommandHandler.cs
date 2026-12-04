using Application.Common.Interfaces;
using Application.Common.Models;
using Application.Features.Messages.Common;
using FluentValidation;
using MediatR;

namespace Application.Features.Messages.Commands.EditMessage;

public sealed class EditMessageCommandHandler
    : IRequestHandler<EditMessageCommand, EditedMessageResponse>
{
    private readonly OwnMessageAccessor _ownMessageAccessor;
    private readonly IApplicationDbContext _context;

    public EditMessageCommandHandler(
        OwnMessageAccessor ownMessageAccessor,
        IApplicationDbContext context)
    {
        _ownMessageAccessor = ownMessageAccessor;
        _context = context;
    }

    public async Task<EditedMessageResponse> Handle(
        EditMessageCommand request,
        CancellationToken cancellationToken)
    {
        var message = await _ownMessageAccessor.GetAsync(
            request.ChannelId,
            request.ConversationId,
            request.MessageId,
            cancellationToken);

        var content = string.IsNullOrWhiteSpace(request.Content)
            ? null
            : request.Content.Trim();

        // Text may only be cleared when the message still carries attachments.
        if (content is null && message.Attachments.Count == 0)
        {
            throw new ValidationException(
                "Message content cannot be empty.");
        }

        if (content != message.Content)
        {
            message.UpdateContent(content, DateTime.UtcNow);

            await _context.SaveChangesAsync(cancellationToken);
        }

        return new EditedMessageResponse(
            message.Id,
            message.Content,
            message.UpdatedAtUtc);
    }
}
