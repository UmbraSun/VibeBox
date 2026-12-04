using Application.Common.Models;
using Application.Features.Search.Queries.Search;
using Application.Features.Search.Queries.SearchMessages;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

[ApiController]
[Authorize]
[Route("api/search")]
public sealed class SearchController : ControllerBase
{
    private readonly ISender _sender;

    public SearchController(ISender sender)
    {
        _sender = sender;
    }

    [HttpGet]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<SearchResponse>> Search(
        [FromQuery] string query,
        CancellationToken cancellationToken)
    {
        return Ok(await _sender.Send(new SearchQuery(query), cancellationToken));
    }

    [HttpGet("messages")]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<MessageSearchResult>>> SearchMessages(
        [FromQuery] string query,
        [FromQuery] Guid? beforeMessageId,
        [FromQuery] int limit = SearchQueryHandler.MessagePageSize,
        CancellationToken cancellationToken = default)
    {
        return Ok(await _sender.Send(
            new SearchMessagesQuery(query, beforeMessageId, limit),
            cancellationToken));
    }
}
