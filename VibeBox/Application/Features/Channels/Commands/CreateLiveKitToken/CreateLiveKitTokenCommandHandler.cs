using Application.Common.Interfaces;
using Application.Common.Models;
using Application.Common.Settings;
using Domain.Enums;
using Application.Features.Spaces.Common;
using MediatR;
using Microsoft.Extensions.Options;

namespace Application.Features.Channels.Commands.CreateLiveKitToken;

public sealed class CreateLiveKitTokenCommandHandler
    : IRequestHandler<CreateLiveKitTokenCommand, LiveKitTokenResponse>
{
    private readonly SpaceAccessGuard _spaceAccessGuard;
    private readonly IUserRepository _userRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly ILiveKitTokenService _liveKitTokenService;
    private readonly LiveKitSettings _liveKitSettings;

    public CreateLiveKitTokenCommandHandler(
        SpaceAccessGuard spaceAccessGuard,
        IUserRepository userRepository,
        ICurrentUserService currentUserService,
        ILiveKitTokenService liveKitTokenService,
        IOptions<LiveKitSettings> liveKitSettings)
    {
        _spaceAccessGuard = spaceAccessGuard;
        _userRepository = userRepository;
        _currentUserService = currentUserService;
        _liveKitTokenService = liveKitTokenService;
        _liveKitSettings = liveKitSettings.Value;
    }

    public async Task<LiveKitTokenResponse> Handle(
        CreateLiveKitTokenCommand request,
        CancellationToken cancellationToken)
    {
        var channel = await _spaceAccessGuard.GetChannelAsync(
            request.ChannelId,
            ChannelType.Voice,
            "LiveKit tokens can only be issued for voice channels.",
            cancellationToken);

        var userId = _currentUserService.UserId;

        var user = await _userRepository.GetByIdAsync(
            userId,
            cancellationToken);

        if (user is null)
            throw new KeyNotFoundException("User was not found.");

        var participantName = user.DisplayName;

        var token = _liveKitTokenService.CreateToken(
            channel.Id,
            userId,
            participantName);

        return new LiveKitTokenResponse(
            _liveKitSettings.Url,
            token,
            channel.Id.ToString());
    }
}