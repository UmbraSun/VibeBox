import { apiClient } from "@/api/apiClient";

/** Mirrors the backend NotificationType enum, which is serialized as a number. */
export const NotificationType = {
    Mention: 0,
    Reply: 1,
    AddedToSpace: 2,
    AddedToConversation: 3,
} as const;

export type NotificationType =
    (typeof NotificationType)[keyof typeof NotificationType];

export interface NotificationResponse {
    id: string;
    type: NotificationType;
    actorId: string;
    actorEmail: string;
    actorDisplayName: string;
    spaceId: string | null;
    spaceName: string | null;
    channelId: string | null;
    channelName: string | null;
    conversationId: string | null;
    conversationName: string | null;
    messageId: string | null;
    messagePreview: string | null;
    createdAtUtc: string;
    readAtUtc: string | null;
}

export const notificationsApi = {
    async getNotifications(
        limit: number,
        beforeNotificationId?: string,
    ): Promise<NotificationResponse[]> {
        const response = await apiClient.get<NotificationResponse[]>(
            "/notifications",
            { params: { limit, beforeNotificationId } },
        );

        return response.data;
    },

    async getUnreadCount(): Promise<number> {
        const response = await apiClient.get<{ count: number }>(
            "/notifications/unread-count",
        );

        return response.data.count;
    },

    async markAsRead(notificationId: string): Promise<void> {
        await apiClient.patch(`/notifications/${notificationId}/read`);
    },

    async markAllAsRead(): Promise<void> {
        await apiClient.patch("/notifications/read-all");
    },
};
