using Application.Common.Models;
using MediatR;

namespace Application.Features.Messages.Commands.EditMessage;

public sealed record EditMessageCommand(
    Guid? ChannelId,
    Guid? ConversationId,
    Guid MessageId,
    string? Content) : IRequest<EditedMessageResponse>;
