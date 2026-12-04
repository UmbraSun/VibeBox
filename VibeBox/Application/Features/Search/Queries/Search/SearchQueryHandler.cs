using Application.Common.Interfaces;
using MediatR;

namespace Application.Features.Search.Queries.Search;

public sealed class SearchQueryHandler : IRequestHandler<SearchQuery, SearchResponse>
{
    public const int MessagePageSize = 20;
    private const int SpaceLimit = 5;
    private const int ChannelLimit = 10;

    private readonly ISearchRepository _searchRepository;
    private readonly ICurrentUserService _currentUserService;

    public SearchQueryHandler(
        ISearchRepository searchRepository,
        ICurrentUserService currentUserService)
    {
        _searchRepository = searchRepository;
        _currentUserService = currentUserService;
    }

    public async Task<SearchResponse> Handle(
        SearchQuery request,
        CancellationToken cancellationToken)
    {
        var userId = _currentUserService.UserId;
        var query = request.Query.Trim();

        // Sequential: the queries share one DbContext, which does not support concurrent operations.
        var spaces = await _searchRepository.SearchSpacesAsync(userId, query, SpaceLimit, cancellationToken);
        var channels = await _searchRepository.SearchChannelsAsync(userId, query, ChannelLimit, cancellationToken);
        var messages = await _searchRepository.SearchMessagesAsync(
            userId,
            query,
            beforeMessageId: null,
            MessagePageSize,
            cancellationToken);

        return new SearchResponse(spaces, channels, messages);
    }
}
