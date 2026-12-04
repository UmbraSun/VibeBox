
import { useEffect } from "react";
import {
    HubConnectionBuilder,
    HubConnectionState,
    LogLevel,
} from "@microsoft/signalr";
import { useAuthStore } from "@/features/auth/store/authStore";
import type { MessageResponse } from "@/api/messagesApi";
import { getErrorMessage } from "@/features/messages/utils/errorUtils";

type ConnectionStatus =
    | "disconnected"
    | "connecting"
    | "connected"
    | "error";

interface MessageHubEvent {
    id: string;
    channelId?: string;
    conversationId?: string;
}

interface MessageCreatedEvent extends MessageHubEvent {
    /** The created message; absent only if the server sent an id-only event. */
    message?: MessageResponse;
}

export interface MessageUpdatedEvent extends MessageHubEvent {
    content: string | null;
    updatedAtUtc: string | null;
}

export interface MessageReactionChangedEvent {
    messageId: string;
    channelId?: string | null;
    conversationId?: string | null;
    emoji: string;
    userId: string;
    added: boolean;
}

interface UseMessageHubOptions {
    channelId?: string;
    conversationId?: string;
    conversationIds?: string[];
    onMessageCreated?: (message?: MessageResponse) => void;
    onMessageDeleted?: (messageId: string) => void;
    onMessageUpdated?: (event: MessageUpdatedEvent) => void;
    onConnected: () => void;
    onStatusChange: (status: ConnectionStatus) => void;
    onError: (message: string) => void;
    onConversationMessageChanged?: (conversationId: string) => void;
    onConversationUpdated?: (conversationId: string) => void;
    onNotificationsChanged?: () => void;
    onMessageReactionChanged?: (
        event: MessageReactionChangedEvent,
    ) => void;
}

export function useMessageHub({
    channelId,
    conversationId,
    conversationIds,
    onMessageCreated,
    onMessageDeleted,
    onMessageUpdated,
    onConnected,
    onStatusChange,
    onError,
    onConversationMessageChanged,
    onConversationUpdated,
    onNotificationsChanged,
    onMessageReactionChanged,
}: UseMessageHubOptions) {
    const conversationIdsKey = conversationIds?.join(",") ?? null;

    useEffect(() => {
        const isConversationList = conversationIdsKey !== null;
        const isConversation = Boolean(conversationId);

        const targetIds = isConversationList
            ? conversationIdsKey.split(",").filter(Boolean)
            : [conversationId ?? channelId].filter(
                (id): id is string => Boolean(id),
            );

        const isNotificationOnly =
            !isConversationList &&
            !conversationId &&
            !channelId &&
            (Boolean(onConversationUpdated) || Boolean(onNotificationsChanged));

        if (
            !isNotificationOnly &&
            targetIds.length === 0
        ) {
            onStatusChange("disconnected");
            return;
        }

        let active = true;

        let connection:
            | ReturnType<HubConnectionBuilder["build"]>
            | null = null;

        const conversationIdSet = new Set(
            targetIds.map((id) => id.toLowerCase()),
        );

        function handleMessageCreated(event: MessageCreatedEvent) {
            if (!active) return;

            if (isConversationList) {
                if (
                    event.conversationId &&
                    conversationIdSet.has(event.conversationId.toLowerCase())
                ) {
                    onConversationMessageChanged?.(event.conversationId);
                }

                return;
            }

            const eventId = isConversation
                ? event.conversationId
                : event.channelId;

            if (eventId?.toLowerCase() === targetIds[0]?.toLowerCase()) {
                onMessageCreated?.(event.message);
            }
        }

        function handleMessageDeleted(event: MessageHubEvent) {
            if (!active) return;

            if (isConversationList) {
                if (
                    event.conversationId &&
                    conversationIdSet.has(event.conversationId.toLowerCase())
                ) {
                    onConversationMessageChanged?.(event.conversationId);
                }

                return;
            }

            const eventId = isConversation
                ? event.conversationId
                : event.channelId;

            if (eventId?.toLowerCase() === targetIds[0]?.toLowerCase()) {
                onMessageDeleted?.(event.id);
            }
        }

        // Conversation lists refresh previews through ConversationUpdated, so edits only matter for an open chat.
        function handleMessageUpdated(event: MessageUpdatedEvent) {
            if (!active || isConversationList) return;

            const eventId = isConversation
                ? event.conversationId
                : event.channelId;

            if (eventId?.toLowerCase() === targetIds[0]?.toLowerCase()) {
                onMessageUpdated?.(event);
            }
        }

        function handleMessageReactionChanged(
            event: MessageReactionChangedEvent,
        ) {
            if (!active) return;

            if (isConversationList) {
                if (
                    event.conversationId &&
                    conversationIdSet.has(event.conversationId.toLowerCase())
                ) {
                    onMessageReactionChanged?.(event);
                }

                return;
            }

            const eventId = isConversation
                ? event.conversationId
                : event.channelId;

            if (eventId?.toLowerCase() === targetIds[0]?.toLowerCase()) {
                onMessageReactionChanged?.(event);
            }
        }

        function handleConversationUpdated(event: {
            conversationId: string;
        }) {
            if (!active) return;

            onConversationUpdated?.(event.conversationId);
        }

        onStatusChange("connecting");

        async function startConnection() {
            const hubUrl = import.meta.env.VITE_MESSAGE_HUB_URL;

            if (!hubUrl) {
                if (active) {
                    onStatusChange("error");
                    onError("VITE_MESSAGE_HUB_URL is not configured.");
                }

                return;
            }

            const target = new HubConnectionBuilder()
                .withUrl(hubUrl, {
                    accessTokenFactory: () =>
                        useAuthStore.getState().accessToken ?? "",
                })
                .withAutomaticReconnect()
                .configureLogging(LogLevel.Information)
                .build();

            connection = target;

            if (onMessageCreated || onConversationMessageChanged) {
                target.on("MessageCreated", handleMessageCreated);
            }

            if (onMessageDeleted || onConversationMessageChanged) {
                target.on("MessageDeleted", handleMessageDeleted);
            }

            if (onMessageUpdated) {
                target.on("MessageUpdated", handleMessageUpdated);
            }

            if (onMessageReactionChanged) {
                target.on(
                    "MessageReactionChanged",
                    handleMessageReactionChanged,
                );
            }

            if (onConversationUpdated) {
                target.on("ConversationUpdated", handleConversationUpdated);
            }

            if (onNotificationsChanged) {
                target.on("NotificationsChanged", () => {
                    if (active) {
                        onNotificationsChanged();
                    }
                });
            }

            async function joinTargets() {
                if (
                    !active ||
                    target.state !== HubConnectionState.Connected
                ) {
                    return;
                }

                for (const id of targetIds) {
                    await target.invoke(
                        isConversationList || isConversation
                            ? "JoinConversation"
                            : "JoinChannel",
                        id,
                    );
                }

                if (active) {
                    onStatusChange("connected");
                    onConnected();
                }
            }

            target.onreconnecting(() => {
                if (active) {
                    onStatusChange("connecting");
                }
            });

            target.onreconnected(async () => {
                try {
                    await joinTargets();
                } catch (error: unknown) {
                    console.error(
                        "[Messages] Failed to rejoin message groups",
                        error,
                    );

                    if (active) {
                        onStatusChange("error");
                        onError(
                            getErrorMessage(
                                error,
                                "Unable to rejoin message groups.",
                            ),
                        );
                    }
                }
            });

            target.onclose(() => {
                if (active) {
                    onStatusChange("disconnected");
                }
            });

            try {
                await target.start();

                if (!active) {
                    await target.stop();
                    return;
                }

                await joinTargets();
            } catch (error: unknown) {
                console.error(
                    "[Messages] SignalR connection failed",
                    error,
                );

                if (active) {
                    onStatusChange("error");
                    onError(
                        getErrorMessage(
                            error,
                            "Unable to connect to the message hub.",
                        ),
                    );
                }
            }
        }

        void startConnection();

        return () => {
            active = false;

            const target = connection;

            if (!target) return;

            void (async () => {
                try {
                    if (
                        !isNotificationOnly &&
                        target.state === HubConnectionState.Connected
                    ) {
                        for (const id of targetIds) {
                            await target.invoke(
                                isConversationList || isConversation
                                    ? "LeaveConversation"
                                    : "LeaveChannel",
                                id,
                            );
                        }
                    }
                } catch {
                    // The connection may already be closed or reconnecting.
                } finally {
                    await target.stop();
                }
            })();
        };
    }, [
        channelId,
        conversationId,
        conversationIdsKey,
        onMessageCreated,
        onMessageDeleted,
        onMessageUpdated,
        onConnected,
        onStatusChange,
        onError,
        onConversationMessageChanged,
        onConversationUpdated,
        onNotificationsChanged,
        onMessageReactionChanged,
    ]);
}
