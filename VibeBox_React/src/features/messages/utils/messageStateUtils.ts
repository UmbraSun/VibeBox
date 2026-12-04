import type {
    EditedMessageResponse,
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
