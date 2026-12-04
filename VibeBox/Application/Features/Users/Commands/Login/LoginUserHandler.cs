using Application.Common.Interfaces;
using Application.Features.Users.Common;
using MediatR;

namespace Application.Features.Users.Commands.Login;

public sealed class LoginUserHandler
    : IRequestHandler<LoginUserCommand, LoginResponse>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly AuthTokenIssuer _tokenIssuer;

    public LoginUserHandler(
        IApplicationDbContext dbContext,
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        IRefreshTokenRepository refreshTokenRepository,
        AuthTokenIssuer tokenIssuer)
    {
        _dbContext = dbContext;
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _refreshTokenRepository = refreshTokenRepository;
        _tokenIssuer = tokenIssuer;
    }

    public async Task<LoginResponse> Handle(
        LoginUserCommand request,
        CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();

        var user = await _userRepository.GetByEmailAsync(
            email,
            cancellationToken);

        if (user is null ||
            !_passwordHasher.Verify(
                request.Password,
                user.PasswordHash))
        {
            throw new UnauthorizedAccessException(
                "Invalid email or password.");
        }

        var response = await _tokenIssuer.IssueAsync(user, cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return response;
    }
}
