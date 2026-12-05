using Application.Common.Models;
using MediatR;

namespace Application.Features.Messages.Commands.SendMessage;

public sealed record SendMessageCommand(
    Guid ChannelId,
    string Content,
    Guid? ReplyToMessageId = null,
    Guid? ClientMessageId = null) : IRequest<MessageResponse>;