import type { ConversationSummaryResponse } from "@/api/conversationsApi";
import { getConversationName } from "@/features/conversations/utils/getConversationName";

interface ConversationListItemProps {
    conversation: ConversationSummaryResponse;
    isActive: boolean;
    onSelect: (conversationId: string, name: string) => void;
}

export function ConversationListItem({
    conversation,
    isActive,
    onSelect,
}: ConversationListItemProps) {
    const name = getConversationName(conversation);
    const lastMessageAt =
        conversation.lastMessageCreatedAtUtc ?? conversation.lastMessageAtUtc;

    return (
        <button
            type="button"
            className={isActive ? "direct-message-item active" : "direct-message-item"}
            onClick={() => onSelect(conversation.id, name)}
        >
            <div className="direct-message-item-info">
                <div className="direct-message-item-title">
                    <span className="direct-message-item-name">{name}</span>

                    {conversation.unreadCount > 0 && (
                        <span
                            className="direct-message-unread-count"
                            aria-label={`${conversation.unreadCount} unread messages`}
                        >
                            {conversation.unreadCount > 99 ? "99+" : conversation.unreadCount}
                        </span>
                    )}
                </div>

                <span className="direct-message-item-preview">
                    {conversation.lastMessageContent?.trim() ||
                        (conversation.lastMessageHasAttachments
                            ? "Attachment"
                            : "No messages yet")}
                </span>
            </div>

            {lastMessageAt && (
                <small className="direct-message-item-date">
                    {new Date(lastMessageAt).toLocaleDateString()}
                </small>
            )}
        </button>
    );
}
