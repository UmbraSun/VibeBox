using Api.Hubs;
using Application.Common.Interfaces;

namespace Api.Services;

/// <summary>
/// Removes a user's open connections from message hub groups after they lose access, so they stop
/// receiving events (including message content) for a space or conversation they no longer belong to.
/// </summary>
public sealed class MessageHubGroupEvictor
{
    private readonly HubGroupEvictionBus _evictionBus;
    private readonly ISpaceRepository _spaceRepository;

    public MessageHubGroupEvictor(
        HubGroupEvictionBus evictionBus,
        ISpaceRepository spaceRepository)
    {
        _evictionBus = evictionBus;
        _spaceRepository = spaceRepository;
    }

    public async Task EvictFromSpaceAsync(
        Guid userId,
        Guid spaceId,
        CancellationToken cancellationToken)
    {
        var channels = await _spaceRepository.GetChannelsAsync(
            spaceId,
            cancellationToken);

        await _evictionBus.EvictAsync(
            userId,
            channels.Select(channel => MessageHub.GetChannelGroupName(channel.Id)).ToArray(),
            cancellationToken);
    }

    public Task EvictFromConversationAsync(
        Guid userId,
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        return _evictionBus.EvictAsync(
            userId,
            [MessageHub.GetConversationGroupName(conversationId)],
            cancellationToken);
    }
}
