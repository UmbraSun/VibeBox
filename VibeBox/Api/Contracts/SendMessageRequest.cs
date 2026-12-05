namespace Api.Contracts;

public sealed record SendMessageRequest(
    string Content,
    Guid? ReplyToMessageId = null,
    Guid? ClientMessageId = null);