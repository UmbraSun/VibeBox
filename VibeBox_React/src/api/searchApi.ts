import { apiClient } from "@/api/apiClient";

export interface MessageSearchResult {
    messageId: string;
    content: string | null;
    senderId: string;
    senderDisplayName: string;
    senderAvatarId: string | null;
    createdAtUtc: string;
    spaceId: string | null;
    spaceName: string | null;
    channelId: string | null;
    channelName: string | null;
    conversationId: string | null;
    /** Group name, or the other member's display name for a direct conversation. */
    conversationName: string | null;
}

export interface SpaceSearchResult {
    id: string;
    name: string;
}

export interface ChannelSearchResult {
    id: string;
    name: string;
    type: string;
    spaceId: string;
    spaceName: string;
}

export interface SearchResponse {
    spaces: SpaceSearchResult[];
    channels: ChannelSearchResult[];
    messages: MessageSearchResult[];
}

export const SEARCH_MIN_LENGTH = 2;
export const MESSAGE_PAGE_SIZE = 20;

export const searchApi = {
    async search(query: string, signal?: AbortSignal): Promise<SearchResponse> {
        const response = await apiClient.get<SearchResponse>("/search", {
            params: { query },
            signal,
        });

        return response.data;
    },

    async searchMessages(
        query: string,
        beforeMessageId: string,
    ): Promise<MessageSearchResult[]> {
        const response = await apiClient.get<MessageSearchResult[]>(
            "/search/messages",
            {
                params: { query, beforeMessageId, limit: MESSAGE_PAGE_SIZE },
            },
        );

        return response.data;
    },
};
