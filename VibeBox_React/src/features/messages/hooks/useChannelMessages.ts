import { useCallback, useEffect, useState } from "react";
import type { MessageResponse } from "@/api/messagesApi";
import { messageService } from "@/features/messages/services/messageService";
import { useMessageHub } from "./useMessageHub";
import { useAuthStore } from "@/features/auth/store/authStore";
import { getCurrentUserId } from "@/features/messages/utils/tokenUtils";
import { applyReactionChange } from "@/features/messages/utils/reactionUtils";
import type {
    MessageReactionChangedEvent,
    MessageUpdatedEvent,
} from "./useMessageHub";
import {
    applyMessageEdit,
    mergeMessages,
    removeMessage,
} from "@/features/messages/utils/messageStateUtils";

type ConnectionStatus =
    | "disconnected"
    | "connecting"
    | "connected"
    | "error";

export function useChannelMessages(channelId: string) {
    const accessToken = useAuthStore((state) => state.accessToken);
    const currentUserId = getCurrentUserId(accessToken);
    const [messages, setMessages] = useState<MessageResponse[]>([]);
    const [connectionStatus, setConnectionStatus] =
        useState<ConnectionStatus>("disconnected");
    const [isLoading, setIsLoading] = useState(true);
    const [isSending, setIsSending] = useState(false);
    const [error, setError] = useState<string | null>(null);

    const loadMessages = useCallback(async () => {
        try {
            const result = await messageService.getMessages(channelId);
            setMessages(result);
            setError(null);
        } catch (requestError: unknown) {
            setError(
                requestError instanceof Error
                    ? requestError.message
                    : "Unable to load messages.",
            );
        } finally {
            setIsLoading(false);
        }
    }, [channelId]);

    const sendMessage = useCallback(
        async (
            content: string,
            replyToMessageId?: string | null,
        ) => {
            const normalizedContent = content.trim();

            if (!normalizedContent || isSending) return;

            setIsSending(true);
            setError(null);

            try {
                await messageService.sendMessage(
                    channelId,
                    normalizedContent,
                    replyToMessageId,
                );
                await loadMessages();
            } catch (requestError: unknown) {
                const message =
                    requestError instanceof Error
                        ? requestError.message
                        : "Unable to send message.";

                setError(message);
                throw requestError;
            } finally {
                setIsSending(false);
            }
        },
        [channelId, isSending, loadMessages],
    );

    const sendAttachments = useCallback(
        async (
            files: File[],
            content?: string,
            replyToMessageId?: string | null,
        ) => {
            if (isSending || files.length === 0) return;

            setIsSending(true);
            setError(null);

            try {
                await messageService.sendAttachments(
                    channelId,
                    files,
                    content,
                    replyToMessageId,
                );
                await loadMessages();
            } catch (requestError: unknown) {
                const message =
                    requestError instanceof Error
                        ? requestError.message
                        : "Unable to upload attachments.";

                setError(message);
                throw requestError;
            } finally {
                setIsSending(false);
            }
        },
        [channelId, isSending, loadMessages],
    );

    const deleteMessage = useCallback(
        async (messageId: string) => {
            setError(null);

            try {
                await messageService.deleteMessage(channelId, messageId);

                setMessages((current) => removeMessage(current, messageId));
            } catch (requestError: unknown) {
                const message =
                    requestError instanceof Error
                        ? requestError.message
                        : "Unable to delete message.";

                setError(message);
                throw requestError;
            }
        },
        [channelId],
    );

    const editMessage = useCallback(
        async (messageId: string, content: string) => {
            setError(null);

            try {
                const result = await messageService.editMessage(
                    channelId,
                    messageId,
                    content,
                );

                setMessages((current) => applyMessageEdit(current, result));
            } catch (requestError: unknown) {
                setError(
                    requestError instanceof Error
                        ? requestError.message
                        : "Unable to edit message.",
                );
                throw requestError;
            }
        },
        [channelId],
    );

    const toggleReaction = useCallback(
        async (messageId: string, emoji: string) => {
            setError(null);

            try {
                await messageService.toggleReaction(
                    channelId,
                    messageId,
                    emoji,
                );

                await loadMessages();
            } catch (requestError: unknown) {
                setError(
                    requestError instanceof Error
                        ? requestError.message
                        : "Unable to toggle reaction.",
                );
            }
        },
        [channelId, loadMessages],
    );

    const handleMessageReactionChanged = useCallback(
        (event: MessageReactionChangedEvent) => {
            if (currentUserId && event.userId === currentUserId) {
                return;
            }

            setMessages((current) =>
                applyReactionChange(current, event, currentUserId),
            );
        },
        [currentUserId],
    );

    const handleMessageCreated = useCallback(
        (message?: MessageResponse) => {
            if (message) {
                setMessages((current) => mergeMessages(current, [message]));
                return;
            }

            void loadMessages();
        },
        [loadMessages],
    );

    const handleMessageDeleted = useCallback((messageId: string) => {
        setMessages((current) => removeMessage(current, messageId));
    }, []);

    const handleMessageUpdated = useCallback((event: MessageUpdatedEvent) => {
        setMessages((current) => applyMessageEdit(current, event));
    }, []);

    const handleConnected = useCallback(() => {
        void loadMessages();
    }, [loadMessages]);

    const handleStatusChange = useCallback((status: ConnectionStatus) => {
        setConnectionStatus(status);
    }, []);

    const handleHubError = useCallback((message: string) => {
        setError(message);
        setIsLoading(false);
    }, []);

    useEffect(() => {
        setMessages([]);
        setIsLoading(true);
        setError(null);
    }, [channelId]);

    useMessageHub({
        channelId,
        onMessageCreated: handleMessageCreated,
        onMessageDeleted: handleMessageDeleted,
        onMessageUpdated: handleMessageUpdated,
        onMessageReactionChanged: handleMessageReactionChanged,
        onConnected: handleConnected,
        onStatusChange: handleStatusChange,
        onError: handleHubError,
    });

    return {
        messages,
        connectionStatus,
        isLoading,
        isSending,
        error,
        sendMessage,
        sendAttachments,
        editMessage,
        deleteMessage,
        toggleReaction,
        reloadMessages: loadMessages,
    };
}