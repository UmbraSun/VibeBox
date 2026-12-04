using Domain.Enums;

namespace Api.Contracts;

public sealed record CreateChannelRequest(
    string Name,
    ChannelType Type);