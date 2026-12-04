using FluentValidation;

namespace Application.Features.Messages.Commands.EditMessage;

public sealed class EditMessageCommandValidator
    : AbstractValidator<EditMessageCommand>
{
    public EditMessageCommandValidator()
    {
        RuleFor(x => x.MessageId)
            .NotEmpty();

        RuleFor(x => x.Content)
            .MaximumLength(4000);
    }
}
