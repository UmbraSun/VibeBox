using System.Text.RegularExpressions;
using Application.Common.Interfaces;
using Domain.Entities;
using Domain.Enums;

namespace Application.Features.Notifications.Common;

/// <summary>
/// Builds mention and reply notifications for a newly created message.
/// A mention is <c>@name</c>, where name is the local part of a member's email (case-insensitive);
/// only current members of the message's space or conversation are notified, never the sender.
/// </summary>
public sealed partial class MessageNotificationFactory
{
    private readonly ISpaceRepository _spaceRepository;
    private readonly IConversationRepository _conversationRepository;

    public MessageNotificationFactory(
        ISpaceRepository spaceRepository,
        IConversationRepository conversationRepository)
    {
        _spaceRepository = spaceRepository;
        _conversationRepository = conversationRepository;
    }

    /// <param name="message">The new message.</param>
    /// <param name="spaceId">The space of the channel; null for conversation messages.</param>
    /// <param name="replyToSenderId">The author of the message being replied to, if any.</param>
    public async Task<IReadOnlyList<Notification>> CreateAsync(
        Message message,
        Guid? spaceId,
        Guid? replyToSenderId,
        CancellationToken cancellationToken)
    {
        var mentionedNames = ExtractMentionedNames(message.Content);

        var replyRecipientId = replyToSenderId == message.SenderId
            ? null
            : replyToSenderId;

        if (mentionedNames.Count == 0 && replyRecipientId is null)
            return [];

        var members = await GetMembersAsync(message, spaceId, cancellationToken);

        var notifications = new List<Notification>();

        foreach (var member in members)
        {
            if (member.Id == message.SenderId)
                continue;

            // A reply that also mentions its recipient produces a single, more specific notification.
            NotificationType? type =
                member.Id == replyRecipientId ? NotificationType.Reply
                : mentionedNames.Contains(GetMentionName(member.Email)) ? NotificationType.Mention
                : null;

            if (type is { } notificationType)
            {
                notifications.Add(Notification.ForMessage(
                    member.Id,
                    notificationType,
                    message,
                    spaceId,
                    message.CreatedAtUtc));
            }
        }

        return notifications;
    }

    private async Task<IEnumerable<User>> GetMembersAsync(
        Message message,
        Guid? spaceId,
        CancellationToken cancellationToken)
    {
        if (spaceId.HasValue)
        {
            var spaceMembers = await _spaceRepository.GetMembersAsync(
                spaceId.Value,
                cancellationToken);

            return spaceMembers.Select(member => member.User);
        }

        return await _conversationRepository.GetMemberUsersAsync(
            message.ConversationId!.Value,
            cancellationToken);
    }

    private static HashSet<string> ExtractMentionedNames(string? content)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrEmpty(content) || !content.Contains('@'))
            return names;

        foreach (Match match in MentionRegex().Matches(content))
        {
            var name = match.Groups[1].Value;

            names.Add(name);
            // "@bob." at the end of a sentence still mentions "bob".
            names.Add(name.TrimEnd('.'));
        }

        return names;
    }

    private static string GetMentionName(string email)
    {
        var separatorIndex = email.IndexOf('@');

        return separatorIndex > 0 ? email[..separatorIndex] : email;
    }

    // The look-behind skips the domain part of email addresses written in the text.
    [GeneratedRegex(@"(?<![\w.%+-])@([\w.%+-]+)")]
    private static partial Regex MentionRegex();
}
