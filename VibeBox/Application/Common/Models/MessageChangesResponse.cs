namespace Application.Common.Models;

/// <summary>
/// Changes since the client's cursor. When <paramref name="HasMore"/> is true the client must reload
/// the chat instead of applying the changes.
/// </summary>
public sealed record MessageChangesResponse(
    string Cursor,
    IReadOnlyList<MessageResponse> Messages,
    IReadOnlyList<Guid> DeletedMessageIds,
    bool HasMore);
