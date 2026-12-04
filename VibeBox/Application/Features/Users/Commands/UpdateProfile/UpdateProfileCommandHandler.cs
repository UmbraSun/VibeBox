using Application.Common.Interfaces;
using Application.Features.Users.Queries.GetCurrentUser;
using MediatR;

namespace Application.Features.Users.Commands.UpdateProfile;

public sealed class UpdateProfileCommandHandler
    : IRequestHandler<UpdateProfileCommand, GetCurrentUserResponse>
{
    private readonly IUserRepository _userRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IApplicationDbContext _context;

    public UpdateProfileCommandHandler(
        IUserRepository userRepository,
        ICurrentUserService currentUserService,
        IApplicationDbContext context)
    {
        _userRepository = userRepository;
        _currentUserService = currentUserService;
        _context = context;
    }

    public async Task<GetCurrentUserResponse> Handle(
        UpdateProfileCommand request,
        CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(_currentUserService.UserId, cancellationToken)
            ?? throw new UnauthorizedAccessException("User was not found.");

        user.UpdateDisplayName(request.DisplayName);

        await _context.SaveChangesAsync(cancellationToken);

        return GetCurrentUserResponse.From(user);
    }
}
