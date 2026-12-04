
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

export interface SendMessageRequest {
    content: string;
    replyToMessageId?: string | null;
}

interface SendMessageResponse {
    id: string;
}

export interface MessageReactionResponse {
    emoji: string;
    count: number;
    reactedByCurrentUser: boolean;
}

export const messagesApi = {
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

    async sendMessage(
        channelId: string,
        request: SendMessageRequest,
    ): Promise<SendMessageResponse> {
        const response = await apiClient.post<SendMessageResponse>(
            `/channels/${channelId}/messages`,
            request,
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

    uploadAttachments: (
        channelId: string,
        files: File[],
        content?: string,
        replyToMessageId?: string | null,
    ) => {
        const formData = new FormData();

        const trimmedContent = content?.trim();

        if (trimmedContent) {
            formData.append("content", trimmedContent);
        }

        if (replyToMessageId) {
            formData.append("replyToMessageId", replyToMessageId);
        }

        files.forEach((file) => {
            formData.append("files", file);
        });

        return apiClient.post<{ id: string }>(
            `/channels/${channelId}/messages/attachments`,
            formData,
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
