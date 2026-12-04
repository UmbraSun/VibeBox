using Application.Common.Interfaces;
using Application.Common.Models;
using MediatR;

namespace Application.Features.Search.Queries.SearchMessages;

public sealed class SearchMessagesQueryHandler
    : IRequestHandler<SearchMessagesQuery, IReadOnlyList<MessageSearchResult>>
{
    private readonly ISearchRepository _searchRepository;
    private readonly ICurrentUserService _currentUserService;

    public SearchMessagesQueryHandler(
        ISearchRepository searchRepository,
        ICurrentUserService currentUserService)
    {
        _searchRepository = searchRepository;
        _currentUserService = currentUserService;
    }

    public Task<IReadOnlyList<MessageSearchResult>> Handle(
        SearchMessagesQuery request,
        CancellationToken cancellationToken)
    {
        return _searchRepository.SearchMessagesAsync(
            _currentUserService.UserId,
            request.Query.Trim(),
            request.BeforeMessageId,
            request.Limit,
            cancellationToken);
    }
}
