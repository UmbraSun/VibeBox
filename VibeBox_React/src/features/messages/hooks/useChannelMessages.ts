import { useCallback, useEffect, useMemo, useState } from "react";
import type { MessageResponse } from "@/api/messagesApi";
import { messageService } from "@/features/messages/services/messageService";
import { useMessageHub } from "./useMessageHub";
import { useMessageSync } from "./useMessageSync";
import { useOutboxSend } from "@/features/messages/outbox/useOutboxSend";
import type { MessageTarget } from "@/features/messages/outbox/types";
import { useAuthStore } from "@/features/auth/store/authStore";
import { getCurrentUserId } from "@/features/messages/utils/tokenUtils";
import { applyReactionChange } from "@/features/messages/utils/reactionUtils";
import type {
    MessageReactionChangedEvent,
    MessageUpdatedEvent,
} from "@/features/realtime/hubEvents";
import { getErrorMessage } from "@/utils/getErrorMessage";
import {
    applyMessageChanges,
    applyMessageEdit,
    mergeMessages,
    removeMessage,
} from "@/features/messages/utils/messageStateUtils";

export function useChannelMessages(channelId: string) {
    const accessToken = useAuthStore((state) => state.accessToken);
    const currentUserId = getCurrentUserId(accessToken);
    const [messages, setMessages] = useState<MessageResponse[]>([]);
    const [isLoading, setIsLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);

    const { reload, catchUp, noteEvent } = useMessageSync({
        chatKey: channelId,
        fetchChanges: (since) => messageService.getChannelChanges(channelId, since),
        loadLatest: () => messageService.getMessages(channelId),
        onLoaded: (result) => {
            setMessages(result);
            setError(null);
            setIsLoading(false);
        },
        onChanges: (changes) => {
            setMessages((current) => applyMessageChanges(current, changes));
            setError(null);
        },
        onError: (requestError) => {
            setError(getErrorMessage(requestError, "Unable to load messages."));
            setIsLoading(false);
        },
    });

    const outboxTarget = useMemo<MessageTarget>(
        () => ({ kind: "channel", id: channelId }),
        [channelId],
    );

    const { sendMessage, sendAttachments, isSending } = useOutboxSend(
        outboxTarget,
        catchUp,
    );

    const deleteMessage = useCallback(
        async (messageId: string) => {
            setError(null);

            try {
                await messageService.deleteMessage(channelId, messageId);

                setMessages((current) => removeMessage(current, messageId));
            } catch (requestError: unknown) {
                setError(getErrorMessage(requestError, "Unable to delete message."));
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
                    getErrorMessage(requestError, "Unable to edit message."),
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

                await catchUp();
            } catch (requestError: unknown) {
                setError(
                    getErrorMessage(requestError, "Unable to toggle reaction."),
                );
            }
        },
        [channelId, catchUp],
    );

    const handleMessageReactionChanged = useCallback(
        (event: MessageReactionChangedEvent) => {
            noteEvent();
            setMessages((current) =>
                applyReactionChange(current, event, currentUserId),
            );
        },
        [noteEvent, currentUserId],
    );

    const handleMessageCreated = useCallback(
        (message?: MessageResponse) => {
            noteEvent();
            if (message) {
                setMessages((current) => mergeMessages(current, [message]));
                return;
            }

            void catchUp();
        },
        [catchUp, noteEvent],
    );

    const handleMessageDeleted = useCallback((messageId: string) => {
        noteEvent();
        setMessages((current) => removeMessage(current, messageId));
    }, [noteEvent]);

    const handleMessageUpdated = useCallback((event: MessageUpdatedEvent) => {
        noteEvent();
        setMessages((current) => applyMessageEdit(current, event));
    }, [noteEvent]);

    useEffect(() => {
        setMessages([]);
        setIsLoading(true);
        setError(null);
        void reload();
    }, [channelId, reload]);

    useMessageHub({
        channelId,
        onMessageCreated: handleMessageCreated,
        onMessageDeleted: handleMessageDeleted,
        onMessageUpdated: handleMessageUpdated,
        onMessageReactionChanged: handleMessageReactionChanged,
        onConnected: catchUp,
    });

    return {
        messages,
        isLoading,
        isSending,
        error,
        sendMessage,
        sendAttachments,
        editMessage,
        deleteMessage,
        toggleReaction,
        reloadMessages: reload,
    };
}
