import type { MessageResponse } from "@/api/messagesApi";
import type { MessageReactionChangedEvent } from "@/features/realtime/hubEvents";

/**
 * Applies a reaction event. The event carries the resulting count, so applying it twice, or after
 * a catch-up that already included it, leaves the same state.
 */
export function applyReactionChange(
    messages: MessageResponse[],
    event: MessageReactionChangedEvent,
    currentUserId: string | null,
): MessageResponse[] {
    const isOwnEvent = Boolean(currentUserId && event.userId === currentUserId);

    return messages.map((message) => {
        if (message.id !== event.messageId) return message;

        const reactions = message.reactions ?? [];
        const existing = reactions.find((reaction) => reaction.emoji === event.emoji);

        if (event.count <= 0) {
            return {
                ...message,
                reactions: reactions.filter((reaction) => reaction.emoji !== event.emoji),
            };
        }

        const updated = {
            emoji: event.emoji,
            count: event.count,
            reactedByCurrentUser: isOwnEvent
                ? event.added
                : existing?.reactedByCurrentUser ?? false,
        };

        return {
            ...message,
            reactions: existing
                ? reactions.map((reaction) => (reaction.emoji === event.emoji ? updated : reaction))
                : [...reactions, updated],
        };
    });
}
