using Api.Hubs;
using Application.Common.Interfaces;
using Microsoft.AspNetCore.SignalR;

namespace Api.Services;

/// <summary>
/// Removes a user's open connections from message hub groups after they lose access, so they stop
/// receiving events (including message content) for a space or conversation they no longer belong to.
/// </summary>
public sealed class MessageHubGroupEvictor
{
    private readonly IHubContext<MessageHub> _messageHub;
    private readonly HubConnectionRegistry _connectionRegistry;
    private readonly ISpaceRepository _spaceRepository;

    public MessageHubGroupEvictor(
        IHubContext<MessageHub> messageHub,
        HubConnectionRegistry connectionRegistry,
        ISpaceRepository spaceRepository)
    {
        _messageHub = messageHub;
        _connectionRegistry = connectionRegistry;
        _spaceRepository = spaceRepository;
    }

    public async Task EvictFromSpaceAsync(
        Guid userId,
        Guid spaceId,
        CancellationToken cancellationToken)
    {
        var connectionIds = _connectionRegistry.GetConnectionIds(userId);

        if (connectionIds.Count == 0)
            return;

        var channels = await _spaceRepository.GetChannelsAsync(
            spaceId,
            cancellationToken);

        await RemoveFromGroupsAsync(
            connectionIds,
            channels.Select(channel => MessageHub.GetChannelGroupName(channel.Id)),
            cancellationToken);
    }

    public Task EvictFromConversationAsync(
        Guid userId,
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        return RemoveFromGroupsAsync(
            _connectionRegistry.GetConnectionIds(userId),
            [MessageHub.GetConversationGroupName(conversationId)],
            cancellationToken);
    }

    private async Task RemoveFromGroupsAsync(
        IReadOnlyCollection<string> connectionIds,
        IEnumerable<string> groupNames,
        CancellationToken cancellationToken)
    {
        foreach (var groupName in groupNames)
        {
            foreach (var connectionId in connectionIds)
            {
                await _messageHub.Groups.RemoveFromGroupAsync(
                    connectionId,
                    groupName,
                    cancellationToken);
            }
        }
    }
}
