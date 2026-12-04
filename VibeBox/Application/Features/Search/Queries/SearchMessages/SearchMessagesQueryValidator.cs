using FluentValidation;

namespace Application.Features.Search.Queries.SearchMessages;

public sealed class SearchMessagesQueryValidator : AbstractValidator<SearchMessagesQuery>
{
    public SearchMessagesQueryValidator()
    {
        RuleFor(x => x.Query).ValidSearchText();

        RuleFor(x => x.Limit).InclusiveBetween(1, 50);
    }
}
