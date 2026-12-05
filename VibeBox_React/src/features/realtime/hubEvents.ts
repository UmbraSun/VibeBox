import type { MessageResponse } from "@/api/messagesApi";

interface MessageLocationEvent {
    channelId?: string | null;
    conversationId?: string | null;
}

export interface MessageCreatedEvent extends MessageLocationEvent {
    id: string;
    /** The created message; absent only if the server sent an id-only event. */
    message?: MessageResponse;
}

export interface MessageDeletedEvent extends MessageLocationEvent {
    id: string;
}

export interface MessageUpdatedEvent extends MessageLocationEvent {
    id: string;
    content: string | null;
    updatedAtUtc: string | null;
}

export interface MessageReactionChangedEvent extends MessageLocationEvent {
    messageId: string;
    emoji: string;
    userId: string;
    added: boolean;
    /** Number of reactions with this emoji after the change. */
    count: number;
}

/** Events the message hub pushes, with their payloads. */
export interface HubEvents {
    MessageCreated: MessageCreatedEvent;
    MessageDeleted: MessageDeletedEvent;
    MessageUpdated: MessageUpdatedEvent;
    MessageReactionChanged: MessageReactionChangedEvent;
    ConversationUpdated: { conversationId: string };
    NotificationsChanged: undefined;
}

export type HubEventName = keyof HubEvents;

export const HUB_EVENT_NAMES: readonly HubEventName[] = [
    "MessageCreated",
    "MessageDeleted",
    "MessageUpdated",
    "MessageReactionChanged",
    "ConversationUpdated",
    "NotificationsChanged",
];
