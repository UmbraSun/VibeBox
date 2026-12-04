import {
    NotificationType,
    type NotificationResponse,
} from "@/api/notificationsApi";

function describeLocation(notification: NotificationResponse): string {
    if (notification.channelName) {
        return `#${notification.channelName}`;
    }

    return notification.conversationName ?? "a direct message";
}

export function getNotificationText(notification: NotificationResponse): string {
    const actor = notification.actorDisplayName;

    switch (notification.type) {
        case NotificationType.Mention:
            return `${actor} mentioned you in ${describeLocation(notification)}`;
        case NotificationType.Reply:
            return `${actor} replied to your message in ${describeLocation(notification)}`;
        case NotificationType.AddedToSpace:
            return `${actor} added you to the space ${notification.spaceName ?? ""}`.trim();
        case NotificationType.AddedToConversation:
            return `${actor} added you to the group ${notification.conversationName ?? ""}`.trim();
        default:
            return `${actor} sent you a notification`;
    }
}
