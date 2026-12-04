using Domain.Entities;
using Domain.Enums;

namespace Application.Common.Models;

public sealed record ChannelResponse(
    Guid Id,
    Guid SpaceId,
    string Name,
    ChannelType Type,
    DateTime CreatedAtUtc)
{
    public static ChannelResponse From(Channel channel) =>
        new(channel.Id, channel.SpaceId, channel.Name, channel.Type, channel.CreatedAtUtc);
}
