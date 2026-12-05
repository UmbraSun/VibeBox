import {
    useCallback,
    useEffect,
    useMemo,
    useRef,
    useState,
} from "react";
import type { MessageResponse } from "@/api/messagesApi";
import { messageService } from "@/features/messages/services/messageService";
import { useMessageHub } from "./useMessageHub";
import { useMessageSync } from "./useMessageSync";
import { useOutboxSend } from "@/features/messages/outbox/useOutboxSend";
import type { MessageTarget } from "@/features/messages/outbox/types";
import type {
    MessageReactionChangedEvent,
    MessageUpdatedEvent,
} from "@/features/realtime/hubEvents";
import {
    applyMessageChanges,
    applyMessageEdit,
    mergeMessages,
    removeMessage,
} from "@/features/messages/utils/messageStateUtils";
import { useAuthStore } from "@/features/auth/store/authStore";
import { getCurrentUserId } from "@/features/messages/utils/tokenUtils";
import { applyReactionChange } from "@/features/messages/utils/reactionUtils";
import { getErrorMessage } from "@/utils/getErrorMessage";

const PAGE_SIZE = 50;

export function useConversationMessages(conversationId: string) {
    const accessToken = useAuthStore((state) => state.accessToken);
    const currentUserId = getCurrentUserId(accessToken);
    const [messages, setMessages] = useState<MessageResponse[]>([]);
    const [isLoading, setIsLoading] = useState(true);
    const [isLoadingOlder, setIsLoadingOlder] = useState(false);
    const [hasMoreMessages, setHasMoreMessages] = useState(true);
    const [error, setError] = useState<string | null>(null);

    const activeConversationIdRef = useRef(conversationId);
    activeConversationIdRef.current = conversationId;

    /** Incremented when the conversation changes or is reloaded, so older pages in flight are dropped. */
    const requestVersionRef = useRef(0);

    const olderRequestRef = useRef<{
        conversationId: string;
        requestVersion: number;
    } | null>(null);

    const { reload, catchUp, noteEvent } = useMessageSync({
        chatKey: conversationId,
        fetchChanges: (since) =>
            messageService.getConversationChanges(conversationId, since),
        loadLatest: () =>
            messageService.getConversationMessages(conversationId, PAGE_SIZE),
        onLoaded: (result) => {
            requestVersionRef.current += 1;
            olderRequestRef.current = null;
            setIsLoadingOlder(false);
            setMessages(result);
            setHasMoreMessages(result.length === PAGE_SIZE);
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

    const loadOlderMessages = useCallback(async () => {
        if (
            isLoading ||
            olderRequestRef.current ||
            !hasMoreMessages ||
            messages.length === 0
        ) {
            return [];
        }

        const requestVersion = requestVersionRef.current;
        const oldestMessageId = messages[0].id;

        const request = {
            conversationId,
            requestVersion,
        };

        olderRequestRef.current = request;
        setIsLoadingOlder(true);

        try {
            const result = await messageService.getConversationMessages(
                conversationId,
                PAGE_SIZE,
                oldestMessageId,
            );

            if (
                activeConversationIdRef.current !== conversationId ||
                requestVersionRef.current !== requestVersion
            ) {
                return [];
            }

            setMessages((current) => mergeMessages(current, result));
            setHasMoreMessages(result.length === PAGE_SIZE);
            setError(null);

            return result;
        } catch (requestError: unknown) {
            if (
                activeConversationIdRef.current === conversationId &&
                requestVersionRef.current === requestVersion
            ) {
                setError(
                    getErrorMessage(
                        requestError,
                        "Unable to load older messages.",
                    ),
                );
            }

            return [];
        } finally {
            if (olderRequestRef.current === request) {
                olderRequestRef.current = null;

                if (
                    activeConversationIdRef.current === conversationId &&
                    requestVersionRef.current === requestVersion
                ) {
                    setIsLoadingOlder(false);
                }
            }
        }
    }, [
        conversationId,
        hasMoreMessages,
        isLoading,
        messages,
    ]);

    const outboxTarget = useMemo<MessageTarget>(
        () => ({ kind: "conversation", id: conversationId }),
        [conversationId],
    );

    const { sendMessage, sendAttachments, isSending } = useOutboxSend(
        outboxTarget,
        catchUp,
    );

    const deleteMessage = useCallback(
        async (messageId: string) => {
            setError(null);

            try {
                await messageService.deleteConversationMessage(
                    conversationId,
                    messageId,
                );

                if (activeConversationIdRef.current !== conversationId) {
                    return;
                }

                setMessages((current) => removeMessage(current, messageId));
            } catch (requestError: unknown) {
                if (activeConversationIdRef.current === conversationId) {
                    setError(
                        getErrorMessage(
                            requestError,
                            "Unable to delete message.",
                        ),
                    );
                }

                throw requestError;
            }
        },
        [conversationId],
    );

    const editMessage = useCallback(
        async (messageId: string, content: string) => {
            setError(null);

            try {
                const result = await messageService.editConversationMessage(
                    conversationId,
                    messageId,
                    content,
                );

                if (activeConversationIdRef.current !== conversationId) {
                    return;
                }

                setMessages((current) => applyMessageEdit(current, result));
            } catch (requestError: unknown) {
                setError(
                    getErrorMessage(requestError, "Unable to edit message."),
                );
                throw requestError;
            }
        },
        [conversationId],
    );

    const toggleReaction = useCallback(
        async (messageId: string, emoji: string) => {
            setError(null);

            try {
                await messageService.toggleConversationReaction(
                    conversationId,
                    messageId,
                    emoji,
                );

                await catchUp();
            } catch (requestError: unknown) {
                if (activeConversationIdRef.current === conversationId) {
                    setError(
                        getErrorMessage(
                            requestError,
                            "Unable to toggle reaction.",
                        ),
                    );
                }
            }
        },
        [conversationId, catchUp],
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

    const handleMessageCreated = useCallback((message?: MessageResponse) => {
        noteEvent();
        if (message) {
            setMessages((current) => mergeMessages(current, [message]));
            return;
        }

        void catchUp();
    }, [catchUp, noteEvent]);

    const handleMessageDeleted = useCallback((messageId: string) => {
        noteEvent();
        setMessages((current) => removeMessage(current, messageId));
    }, [noteEvent]);

    const handleMessageUpdated = useCallback((event: MessageUpdatedEvent) => {
        noteEvent();
        setMessages((current) => applyMessageEdit(current, event));
    }, [noteEvent]);

    useEffect(() => {
        requestVersionRef.current += 1;
        olderRequestRef.current = null;

        setMessages([]);
        setIsLoading(true);
        setIsLoadingOlder(false);
        setHasMoreMessages(true);
        setError(null);

        void reload();
    }, [conversationId, reload]);

    useMessageHub({
        conversationId,
        onMessageCreated: handleMessageCreated,
        onMessageDeleted: handleMessageDeleted,
        onMessageUpdated: handleMessageUpdated,
        onMessageReactionChanged: handleMessageReactionChanged,
        onConnected: catchUp,
    });

    return {
        messages,
        isLoading,
        isLoadingOlder,
        hasMoreMessages,
        isSending,
        error,
        sendMessage,
        sendAttachments,
        editMessage,
        deleteMessage,
        loadOlderMessages,
        toggleReaction,
        reloadMessages: catchUp,
    };
}
