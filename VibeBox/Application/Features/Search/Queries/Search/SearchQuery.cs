using Application.Common.Models;
using MediatR;

namespace Application.Features.Search.Queries.Search;

/// <summary>Searches spaces, channels and the first page of messages the current user can access.</summary>
public sealed record SearchQuery(string Query) : IRequest<SearchResponse>;

public sealed record SearchResponse(
    IReadOnlyList<SpaceSearchResult> Spaces,
    IReadOnlyList<ChannelSearchResult> Channels,
    IReadOnlyList<MessageSearchResult> Messages);
