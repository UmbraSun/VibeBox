import { useEffect, useRef } from "react";
import type { MessageResponse } from "@/api/messagesApi";
import { onHubEvent, subscribe } from "@/features/realtime/messageHubConnection";
import type {
    MessageReactionChangedEvent,
    MessageUpdatedEvent,
} from "@/features/realtime/hubEvents";

interface UseMessageHubOptions {
    /** Events of one open channel. */
    channelId?: string;
    /** Events of one open conversation. */
    conversationId?: string;
    /** Events of a conversation list: each change is reported by conversation id. */
    conversationIds?: string[];
    onMessageCreated?: (message?: MessageResponse) => void;
    onMessageDeleted?: (messageId: string) => void;
    onMessageUpdated?: (event: MessageUpdatedEvent) => void;
    onMessageReactionChanged?: (event: MessageReactionChangedEvent) => void;
    onConversationMessageChanged?: (conversationId: string) => void;
    onConversationUpdated?: (conversationId: string) => void;
    onNotificationsChanged?: () => void;
    /**
     * Runs once the subscription is active and again after every reconnect that may have missed
     * events: the moment to load or catch up on state.
     */
    onConnected?: () => void;
}

const sameId = (a: string | null | undefined, b: string | undefined) =>
    Boolean(a && b && a.toLowerCase() === b.toLowerCase());

/** Message hub events for a channel, a conversation, a conversation list, or the user alone. */
export function useMessageHub(options: UseMessageHubOptions) {
    const { channelId, conversationId, conversationIds } = options;

    const optionsRef = useRef(options);
    useEffect(() => {
        optionsRef.current = options;
    });

    const conversationIdsKey = conversationIds?.join(",") ?? null;

    useEffect(() => {
        const listIds = conversationIdsKey?.split(",").filter(Boolean) ?? null;
        const listIdSet = new Set(listIds?.map((id) => id.toLowerCase()));
        const handlers = () => optionsRef.current;

        /** The open chat's id if the event belongs to it, for single-chat subscriptions. */
        const isOpenChat = (event: { channelId?: string | null; conversationId?: string | null }) =>
            conversationId
                ? sameId(event.conversationId, conversationId)
                : sameId(event.channelId, channelId);

        const listConversationId = (event: { conversationId?: string | null }) =>
            event.conversationId && listIdSet.has(event.conversationId.toLowerCase())
                ? event.conversationId
                : null;

        const offs = [
            onHubEvent("MessageCreated", (event) => {
                if (listIds) {
                    const id = listConversationId(event);
                    if (id) handlers().onConversationMessageChanged?.(id);
                } else if (isOpenChat(event)) {
                    handlers().onMessageCreated?.(event.message);
                }
            }),
            onHubEvent("MessageDeleted", (event) => {
                if (listIds) {
                    const id = listConversationId(event);
                    if (id) handlers().onConversationMessageChanged?.(id);
                } else if (isOpenChat(event)) {
                    handlers().onMessageDeleted?.(event.id);
                }
            }),
            // Conversation lists refresh previews through ConversationUpdated; edits only matter in a chat.
            onHubEvent("MessageUpdated", (event) => {
                if (!listIds && isOpenChat(event)) handlers().onMessageUpdated?.(event);
            }),
            onHubEvent("MessageReactionChanged", (event) => {
                if (listIds ? listConversationId(event) : isOpenChat(event)) {
                    handlers().onMessageReactionChanged?.(event);
                }
            }),
            onHubEvent("ConversationUpdated", (event) =>
                handlers().onConversationUpdated?.(event.conversationId)),
            onHubEvent("NotificationsChanged", () => handlers().onNotificationsChanged?.()),
        ];

        const release = subscribe(
            {
                channelIds: !listIds && !conversationId && channelId ? [channelId] : [],
                conversationIds: listIds ?? (conversationId ? [conversationId] : []),
            },
            () => handlers().onConnected?.(),
        );

        return () => {
            release();
            offs.forEach((off) => off());
        };
    }, [channelId, conversationId, conversationIdsKey]);
}
