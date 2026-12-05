import type {
    EditedMessageResponse,
    MessageChangesResponse,
    MessageResponse,
} from "@/api/messagesApi";

/** Applies an edit to the message itself and to reply previews that quote it. */
export function applyMessageEdit(
    messages: MessageResponse[],
    edit: EditedMessageResponse,
): MessageResponse[] {
    return messages.map((message) => {
        if (message.id === edit.id) {
            return {
                ...message,
                content: edit.content,
                updatedAtUtc: edit.updatedAtUtc,
            };
        }

        if (message.replyToMessage?.id === edit.id) {
            return {
                ...message,
                replyToMessage: {
                    ...message.replyToMessage,
                    content: edit.content,
                },
            };
        }

        return message;
    });
}

/**
 * Removes a message and detaches replies that quoted it,
 * mirroring the server, which clears the reply reference on delete.
 */
export function removeMessage(
    messages: MessageResponse[],
    messageId: string,
): MessageResponse[] {
    return messages
        .filter((message) => message.id !== messageId)
        .map((message) =>
            message.replyToMessageId === messageId
                ? { ...message, replyToMessageId: null, replyToMessage: null }
                : message,
        );
}

/** Adds or replaces messages by id, keeping chronological order. */
export function mergeMessages(
    current: MessageResponse[],
    incoming: MessageResponse[],
): MessageResponse[] {
    const messagesById = new Map(
        current.map((message) => [message.id, message]),
    );

    for (const message of incoming) {
        messagesById.set(message.id, message);
    }

    return [...messagesById.values()].sort((a, b) => {
        const dateDifference =
            new Date(a.createdAtUtc).getTime() -
            new Date(b.createdAtUtc).getTime();

        return dateDifference || a.id.localeCompare(b.id);
    });
}

/**
 * Applies a change-feed result: removes deleted messages and upserts changed ones. A changed
 * message older than everything loaded is skipped, so catching up never leaves a gap in history.
 */
export function applyMessageChanges(
    current: MessageResponse[],
    changes: Pick<MessageChangesResponse, "messages" | "deletedMessageIds">,
): MessageResponse[] {
    const remaining = changes.deletedMessageIds.reduce(removeMessage, current);

    const loadedIds = new Set(remaining.map((message) => message.id));
    const oldestLoadedAt = remaining.length > 0
        ? new Date(remaining[0].createdAtUtc).getTime()
        : null;

    const relevant = changes.messages.filter(
        (message) =>
            oldestLoadedAt === null ||
            loadedIds.has(message.id) ||
            new Date(message.createdAtUtc).getTime() >= oldestLoadedAt,
    );

    return relevant.length > 0 ? mergeMessages(remaining, relevant) : remaining;
}
