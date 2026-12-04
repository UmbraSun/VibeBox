using Domain.Entities;
using FluentValidation;

namespace Application.Features.Users.Commands.UpdateProfile;

public sealed class UpdateProfileCommandValidator : AbstractValidator<UpdateProfileCommand>
{
    public UpdateProfileCommandValidator()
    {
        RuleFor(x => x.DisplayName)
            .Must(name => !string.IsNullOrWhiteSpace(name))
            .WithMessage("Display name is required.")
            .Must(name => name is null || name.Trim().Length <= User.DisplayNameMaxLength)
            .WithMessage($"Display name must be at most {User.DisplayNameMaxLength} characters.");
    }
}
