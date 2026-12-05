using Application.Common.Models;
using MediatR;

namespace Application.Features.Messages.Queries.GetMessageChanges;

/// <summary>Without <paramref name="Since"/>, returns only a cursor to start from.</summary>
public sealed record GetMessageChangesQuery(
    MessageLocation Location,
    string? Since) : IRequest<MessageChangesResponse>;
