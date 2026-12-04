using FluentValidation;

namespace Application.Features.Search.Queries.Search;

public sealed class SearchQueryValidator : AbstractValidator<SearchQuery>
{
    public SearchQueryValidator()
    {
        RuleFor(x => x.Query).ValidSearchText();
    }
}
