
import { apiClient } from "@/api/apiClient";

export interface MessageAttachmentResponse {
    id: string;
    fileName: string;
    contentType: string;
    sizeBytes: number;
}

export interface MessageResponse {
    id: string;
    channelId: string | null;
    senderId: string;
    senderEmail: string;
    senderDisplayName: string;
    senderAvatarId: string | null;
    content: string | null;
    createdAtUtc: string;
    updatedAtUtc: string | null;
    attachments: MessageAttachmentResponse[];
    replyToMessageId: string | null;
    replyToMessage: MessageReplyResponse | null;
    reactions: MessageReactionResponse[];
}

export interface EditedMessageResponse {
    id: string;
    content: string | null;
    updatedAtUtc: string | null;
}

export interface MessageReplyResponse {
    id: string;
    senderId: string;
    senderEmail: string;
    senderDisplayName: string;
    content: string | null;
}

export interface MessageReactionResponse {
    emoji: string;
    count: number;
    reactedByCurrentUser: boolean;
}

/** Changes of a chat since a cursor (see the server change feed). */
export interface MessageChangesResponse {
    cursor: string;
    messages: MessageResponse[];
    deletedMessageIds: string[];
    /** Too many changes to list: reload the chat instead. */
    hasMore: boolean;
}

export const messagesApi = {
    /** Without `since`, returns only the current cursor. */
    async getChannelMessageChanges(
        channelId: string,
        since?: string,
    ): Promise<MessageChangesResponse> {
        const response = await apiClient.get<MessageChangesResponse>(
            `/channels/${channelId}/messages/changes`,
            { params: { since } },
        );

        return response.data;
    },

    async getChannelMessages(
        channelId: string,
        limit = 50,
    ): Promise<MessageResponse[]> {
        const response = await apiClient.get<MessageResponse[]>(
            `/channels/${channelId}/messages`,
            { params: { limit } },
        );

        return response.data;
    },

    async editMessage(
        channelId: string,
        messageId: string,
        content: string,
    ): Promise<EditedMessageResponse> {
        const response = await apiClient.patch<EditedMessageResponse>(
            `/channels/${channelId}/messages/${messageId}`,
            { content },
        );

        return response.data;
    },

    async deleteMessage(
        channelId: string,
        messageId: string,
    ): Promise<void> {
        await apiClient.delete(
            `/channels/${channelId}/messages/${messageId}`,
        );
    },

    async getAttachment(
        attachmentId: string,
        signal?: AbortSignal,
    ): Promise<Blob> {
        const response = await apiClient.get<Blob>(
            `/attachments/${attachmentId}`,
            {
                responseType: "blob",
                signal,
            },
        );

        return response.data;
    },

    async toggleReaction(
        conversationId: string,
        messageId: string,
        emoji: string,
    ): Promise<boolean> {
        const response = await apiClient.post<boolean>(
            `/conversations/${conversationId}/messages/${messageId}/reactions`,
            { emoji },
        );

        return response.data;
    },
};
