using FluentValidation;

namespace Application.Features.Notifications.Queries.GetNotifications;

public sealed class GetNotificationsQueryValidator
    : AbstractValidator<GetNotificationsQuery>
{
    public GetNotificationsQueryValidator()
    {
        RuleFor(x => x.Limit)
            .InclusiveBetween(1, 50);
    }
}
