import type { ConversationSummaryResponse } from "@/api/conversationsApi";

export function getConversationName(conversation: ConversationSummaryResponse): string {
    return conversation.type.toLowerCase() === "group"
        ? conversation.name ?? "Group"
        : conversation.otherUserDisplayName ?? "Conversation";
}
