namespace Application.Common.Models;

public sealed record EditedMessageResponse(
    Guid Id,
    string? Content,
    DateTime? UpdatedAtUtc);
