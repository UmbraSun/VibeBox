using Application.Common.Models;
using MediatR;

namespace Application.Features.Search.Queries.SearchMessages;

/// <summary>Further pages of message search results, older than <paramref name="BeforeMessageId"/>.</summary>
public sealed record SearchMessagesQuery(
    string Query,
    Guid? BeforeMessageId,
    int Limit) : IRequest<IReadOnlyList<MessageSearchResult>>;
