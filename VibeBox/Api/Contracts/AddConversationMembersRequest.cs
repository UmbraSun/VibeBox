using System.ComponentModel.DataAnnotations;

namespace Api.Contracts;

public sealed record AddConversationMembersRequest(
    [Required]
    [MinLength(1)]
    IReadOnlyList<Guid> UserIds);