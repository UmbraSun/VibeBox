using Application.Common.Interfaces;
using Application.Common.Settings;
using Application.Features.Users.Commands.Login;
using Domain.Entities;
using Microsoft.Extensions.Options;

namespace Application.Features.Users.Common;

/// <summary>
/// Issues an access token and a new refresh token for a user. The refresh token is added
/// to the unit of work; the caller saves it together with its other changes.
/// </summary>
public sealed class AuthTokenIssuer
{
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly ITokenService _tokenService;
    private readonly JwtSettings _jwtSettings;

    public AuthTokenIssuer(
        IRefreshTokenRepository refreshTokenRepository,
        ITokenService tokenService,
        IOptions<JwtSettings> jwtSettings)
    {
        _refreshTokenRepository = refreshTokenRepository;
        _tokenService = tokenService;
        _jwtSettings = jwtSettings.Value;
    }

    public async Task<LoginResponse> IssueAsync(
        User user,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;

        var accessToken = _tokenService.CreateAccessToken(user);
        var refreshToken = _tokenService.CreateRefreshToken();
        var refreshTokenExpiresAt = now.AddDays(_jwtSettings.RefreshTokenLifetimeDays);

        await _refreshTokenRepository.AddAsync(
            new RefreshToken(
                Guid.NewGuid(),
                user.Id,
                _tokenService.HashRefreshToken(refreshToken),
                refreshTokenExpiresAt,
                now),
            cancellationToken);

        return new LoginResponse(
            accessToken,
            refreshToken,
            now.AddMinutes(_jwtSettings.AccessTokenLifetimeMinutes),
            refreshTokenExpiresAt);
    }
}
