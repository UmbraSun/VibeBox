
import type { MessageResponse } from "@/api/messagesApi";
import { MessageItem } from "./MessageItem";

interface MessageListProps {
    messages: MessageResponse[];
    isLoading: boolean;
    isLoadingOlder: boolean;
    unreadMessageId: string | null;
    currentUserId: string | null;
    deletingMessageId: string | null;
    onDelete: (messageId: string) => void;
    onEdit: (messageId: string, content: string) => Promise<void>;
    onReply: (message: MessageResponse) => void;
    onJumpToMessage: (messageId: string) => void;
    onImageClick: (url: string, fileName: string) => void;
    onToggleReaction: (messageId: string, emoji: string) => void;
}

export function MessageList({
    messages,
    isLoading,
    isLoadingOlder,
    unreadMessageId,
    currentUserId,
    deletingMessageId,
    onDelete,
    onEdit,
    onReply,
    onJumpToMessage,
    onImageClick,
    onToggleReaction,
}: MessageListProps) {
    if (isLoading) {
        return <p>Loading messages...</p>;
    }

    if (messages.length === 0) {
        return <p>No messages yet. Start the conversation!</p>;
    }

    return (
        <>
            {isLoadingOlder && (
                <p className="channel-chat-loading-older">
                    Loading older messages...
                </p>
            )}

            {messages.map((message) => (
                <div key={message.id}>
                    {message.id === unreadMessageId && (
                        <div className="channel-chat-unread-divider">
                            <span>Unread messages</span>
                        </div>
                    )}

                    <MessageItem
                        message={message}
                        currentUserId={currentUserId}
                        deletingMessageId={deletingMessageId}
                        onDelete={onDelete}
                        onEdit={onEdit}
                        onReply={onReply}
                        onJumpToMessage={onJumpToMessage}
                        onImageClick={onImageClick}
                        onToggleReaction={onToggleReaction}
                    />
                </div>
            ))}
        </>
    );
}
