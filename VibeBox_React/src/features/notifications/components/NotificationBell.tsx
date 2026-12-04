import { useEffect, useRef, useState } from "react";
import type { NotificationResponse } from "@/api/notificationsApi";
import { useNotifications } from "@/features/notifications/hooks/useNotifications";
import { getNotificationText } from "@/features/notifications/utils/notificationText";

interface NotificationBellProps {
    onOpenNotification: (notification: NotificationResponse) => void;
}

export function NotificationBell({ onOpenNotification }: NotificationBellProps) {
    const [isOpen, setIsOpen] = useState(false);
    const containerRef = useRef<HTMLDivElement>(null);

    const {
        unreadCount,
        notifications,
        hasMore,
        isLoading,
        error,
        loadMore,
        markAsRead,
        markAllAsRead,
    } = useNotifications(isOpen);

    useEffect(() => {
        if (!isOpen) return;

        function handlePointerDown(event: PointerEvent) {
            if (!containerRef.current?.contains(event.target as Node)) {
                setIsOpen(false);
            }
        }

        function handleKeyDown(event: KeyboardEvent) {
            if (event.key === "Escape") {
                setIsOpen(false);
            }
        }

        document.addEventListener("pointerdown", handlePointerDown);
        document.addEventListener("keydown", handleKeyDown);

        return () => {
            document.removeEventListener("pointerdown", handlePointerDown);
            document.removeEventListener("keydown", handleKeyDown);
        };
    }, [isOpen]);

    function handleOpen(notification: NotificationResponse) {
        if (!notification.readAtUtc) {
            void markAsRead(notification.id);
        }

        setIsOpen(false);
        onOpenNotification(notification);
    }

    return (
        <div className="notification-bell" ref={containerRef}>
            <button
                type="button"
                className="notification-bell__button"
                aria-label={
                    unreadCount > 0
                        ? `Notifications, ${unreadCount} unread`
                        : "Notifications"
                }
                aria-expanded={isOpen}
                onClick={() => setIsOpen((current) => !current)}
            >
                🔔
                {unreadCount > 0 && (
                    <span className="notification-bell__badge">
                        {unreadCount > 99 ? "99+" : unreadCount}
                    </span>
                )}
            </button>

            {isOpen && (
                <div className="notification-panel" role="dialog" aria-label="Notifications">
                    <div className="notification-panel__header">
                        <h3>Notifications</h3>

                        <button
                            type="button"
                            onClick={() => void markAllAsRead()}
                            disabled={unreadCount === 0}
                        >
                            Mark all as read
                        </button>
                    </div>

                    {error && (
                        <p className="form-error" role="alert">
                            {error}
                        </p>
                    )}

                    <div className="notification-panel__list">
                        {notifications.map((notification) => (
                            <button
                                key={notification.id}
                                type="button"
                                className={`notification-item ${
                                    notification.readAtUtc ? "" : "is-unread"
                                }`}
                                onClick={() => handleOpen(notification)}
                            >
                                <span className="notification-item__text">
                                    {getNotificationText(notification)}
                                </span>

                                {notification.messagePreview && (
                                    <span className="notification-item__preview">
                                        {notification.messagePreview}
                                    </span>
                                )}

                                <time dateTime={notification.createdAtUtc}>
                                    {new Date(notification.createdAtUtc).toLocaleString()}
                                </time>
                            </button>
                        ))}

                        {isLoading && (
                            <p className="rooms-message">Loading...</p>
                        )}

                        {!isLoading && notifications.length === 0 && (
                            <p className="rooms-message">No notifications yet.</p>
                        )}

                        {!isLoading && hasMore && (
                            <button
                                type="button"
                                className="notification-panel__more"
                                onClick={() => void loadMore()}
                            >
                                Load more
                            </button>
                        )}
                    </div>
                </div>
            )}
        </div>
    );
}
