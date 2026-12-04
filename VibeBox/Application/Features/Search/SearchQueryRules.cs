using FluentValidation;

namespace Application.Features.Search;

internal static class SearchQueryRules
{
    public const int MinLength = 2;
    public const int MaxLength = 100;

    public static IRuleBuilderOptions<T, string> ValidSearchText<T>(this IRuleBuilder<T, string> rule) =>
        rule
            .Must(text => text is not null && text.Trim().Length is >= MinLength and <= MaxLength)
            .WithMessage($"Search text must be between {MinLength} and {MaxLength} characters.");
}
