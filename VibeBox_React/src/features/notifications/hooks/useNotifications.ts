import { useCallback, useEffect, useRef, useState } from "react";
import {
    notificationsApi,
    type NotificationResponse,
} from "@/api/notificationsApi";
import { useMessageHub } from "@/features/messages/hooks/useMessageHub";
import { getErrorMessage } from "@/features/messages/utils/errorUtils";

const PAGE_SIZE = 20;

/**
 * Unread counter plus the notification list, which is loaded only while the panel is open.
 * Both are refreshed whenever the server reports a change.
 */
export function useNotifications(isPanelOpen: boolean) {
    const [unreadCount, setUnreadCount] = useState(0);
    const [notifications, setNotifications] = useState<NotificationResponse[]>([]);
    const [hasMore, setHasMore] = useState(false);
    const [isLoading, setIsLoading] = useState(false);
    const [error, setError] = useState<string | null>(null);

    const isPanelOpenRef = useRef(isPanelOpen);

    useEffect(() => {
        isPanelOpenRef.current = isPanelOpen;
    }, [isPanelOpen]);

    const loadUnreadCount = useCallback(async () => {
        try {
            setUnreadCount(await notificationsApi.getUnreadCount());
        } catch (requestError: unknown) {
            setError(
                getErrorMessage(requestError, "Unable to load notifications."),
            );
        }
    }, []);

    const loadLatest = useCallback(async () => {
        setIsLoading(true);

        try {
            const result = await notificationsApi.getNotifications(PAGE_SIZE);

            setNotifications(result);
            setHasMore(result.length === PAGE_SIZE);
            setError(null);
        } catch (requestError: unknown) {
            setError(
                getErrorMessage(requestError, "Unable to load notifications."),
            );
        } finally {
            setIsLoading(false);
        }
    }, []);

    const loadMore = useCallback(async () => {
        const oldest = notifications.at(-1);

        if (!oldest || isLoading) return;

        setIsLoading(true);

        try {
            const result = await notificationsApi.getNotifications(
                PAGE_SIZE,
                oldest.id,
            );

            setNotifications((current) => [...current, ...result]);
            setHasMore(result.length === PAGE_SIZE);
        } catch (requestError: unknown) {
            setError(
                getErrorMessage(requestError, "Unable to load notifications."),
            );
        } finally {
            setIsLoading(false);
        }
    }, [isLoading, notifications]);

    const refresh = useCallback(() => {
        void loadUnreadCount();

        if (isPanelOpenRef.current) {
            void loadLatest();
        }
    }, [loadLatest, loadUnreadCount]);

    const markAsRead = useCallback(
        async (notificationId: string) => {
            const readAtUtc = new Date().toISOString();

            setNotifications((current) =>
                current.map((notification) =>
                    notification.id === notificationId
                        ? { ...notification, readAtUtc }
                        : notification,
                ),
            );
            setUnreadCount((current) => Math.max(0, current - 1));

            try {
                await notificationsApi.markAsRead(notificationId);
            } catch (requestError: unknown) {
                setError(
                    getErrorMessage(requestError, "Unable to update notifications."),
                );
                refresh();
            }
        },
        [refresh],
    );

    const markAllAsRead = useCallback(async () => {
        const readAtUtc = new Date().toISOString();

        setNotifications((current) =>
            current.map((notification) => ({
                ...notification,
                readAtUtc: notification.readAtUtc ?? readAtUtc,
            })),
        );
        setUnreadCount(0);

        try {
            await notificationsApi.markAllAsRead();
        } catch (requestError: unknown) {
            setError(
                getErrorMessage(requestError, "Unable to update notifications."),
            );
            refresh();
        }
    }, [refresh]);

    useEffect(() => {
        if (isPanelOpen) {
            void loadLatest();
        }
    }, [isPanelOpen, loadLatest]);

    // The initial connect and every reconnect resynchronise the counter.
    const handleConnected = useCallback(() => {
        refresh();
    }, [refresh]);

    const handleStatusChange = useCallback(() => {}, []);

    const handleHubError = useCallback((message: string) => {
        setError(message);
    }, []);

    useMessageHub({
        onNotificationsChanged: refresh,
        onConnected: handleConnected,
        onStatusChange: handleStatusChange,
        onError: handleHubError,
    });

    return {
        unreadCount,
        notifications,
        hasMore,
        isLoading,
        error,
        loadMore,
        markAsRead,
        markAllAsRead,
    };
}
