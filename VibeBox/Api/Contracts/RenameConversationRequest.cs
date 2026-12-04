using System.ComponentModel.DataAnnotations;

namespace Api.Contracts;

public sealed record RenameConversationRequest(
    [Required]
    [StringLength(200, MinimumLength = 1)]
    string Name);