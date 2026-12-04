using Application.Common.Interfaces;
using Application.Features.Users.Commands.Login;
using Application.Features.Users.Common;
using FluentValidation;
using FluentValidation.Results;
using MediatR;

namespace Application.Features.Users.Commands.ChangePassword;

public sealed class ChangePasswordCommandHandler
    : IRequestHandler<ChangePasswordCommand, LoginResponse>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly IUserRepository _userRepository;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ICurrentUserService _currentUserService;
    private readonly AuthTokenIssuer _tokenIssuer;

    public ChangePasswordCommandHandler(
        IApplicationDbContext dbContext,
        IUserRepository userRepository,
        IRefreshTokenRepository refreshTokenRepository,
        IPasswordHasher passwordHasher,
        ICurrentUserService currentUserService,
        AuthTokenIssuer tokenIssuer)
    {
        _dbContext = dbContext;
        _userRepository = userRepository;
        _refreshTokenRepository = refreshTokenRepository;
        _passwordHasher = passwordHasher;
        _currentUserService = currentUserService;
        _tokenIssuer = tokenIssuer;
    }

    public async Task<LoginResponse> Handle(
        ChangePasswordCommand request,
        CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(_currentUserService.UserId, cancellationToken)
            ?? throw new UnauthorizedAccessException("User was not found.");

        // A 400 rather than 401: the session itself is valid and must not be signed out.
        if (!_passwordHasher.Verify(request.CurrentPassword, user.PasswordHash))
        {
            throw new ValidationException(
            [
                new ValidationFailure(
                    nameof(request.CurrentPassword),
                    "The current password is incorrect.")
            ]);
        }

        user.ChangePasswordHash(_passwordHasher.Hash(request.NewPassword));

        var now = DateTime.UtcNow;

        var activeTokens = await _refreshTokenRepository.GetActiveByUserIdAsync(
            user.Id,
            now,
            cancellationToken);

        foreach (var token in activeTokens)
        {
            token.Revoke(now);
        }

        var response = await _tokenIssuer.IssueAsync(user, cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return response;
    }
}
