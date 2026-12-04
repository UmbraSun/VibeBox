
import { UserAvatar } from "@/features/profile/components/UserAvatar";
import { useState } from "react";
import type { MessageResponse } from "@/api/messagesApi";
import { formatFileSize } from "@/features/messages/utils/fileValidation";
import { MessageAttachmentPreview } from "./MessageAttachmentPreview";
import { MessageEditForm } from "./MessageEditForm";

interface MessageItemProps {
    message: MessageResponse;
    currentUserId: string | null;
    deletingMessageId: string | null;
    onDelete: (messageId: string) => void;
    onEdit: (messageId: string, content: string) => Promise<void>;
    onReply: (message: MessageResponse) => void;
    onJumpToMessage: (messageId: string) => void;
    onImageClick: (url: string, fileName: string) => void;
    onToggleReaction: (messageId: string, emoji: string) => void;
}

const AVAILABLE_REACTIONS = ["👍", "❤️", "😂", "😮", "😢", "🔥"];

export function MessageItem({
    message,
    currentUserId,
    deletingMessageId,
    onDelete,
    onEdit,
    onReply,
    onJumpToMessage,
    onImageClick,
    onToggleReaction,
}: MessageItemProps) {
    const [isEditing, setIsEditing] = useState(false);

    const isOwnMessage =
        !!currentUserId &&
        message.senderId.toLowerCase() === currentUserId.toLowerCase();

    const isBusy = deletingMessageId !== null || isEditing;

    async function handleSaveEdit(content: string) {
        await onEdit(message.id, content);
        setIsEditing(false);
    }

    return (
        <article
            className="channel-chat-message"
            data-message-id={message.id}
            data-message-created-at={message.createdAtUtc}
        >
            {message.replyToMessageId && (
                <button
                    type="button"
                    className="channel-chat-reply-preview"
                    onClick={() =>
                        onJumpToMessage(message.replyToMessageId!)
                    }
                >
                    <strong>
                        {message.replyToMessage?.senderDisplayName ??
                            "Original message"}
                    </strong>

                    <span>
                        {message.replyToMessage?.content ??
                            "Original message is unavailable"}
                    </span>
                </button>
            )}

            <div className="channel-chat-message-header">
                <div className="channel-chat-message-author">
                    <UserAvatar
                        displayName={message.senderDisplayName}
                        avatarId={message.senderAvatarId}
                        size="small"
                    />
                    <strong>{message.senderDisplayName}</strong>

                    <button
                        type="button"
                        onClick={() => onReply(message)}
                        disabled={isBusy}
                    >
                        Reply
                    </button>

                    {isOwnMessage && (
                        <>
                            <button
                                type="button"
                                onClick={() => setIsEditing(true)}
                                disabled={isBusy}
                            >
                                Edit
                            </button>

                            <button
                                type="button"
                                className="channel-chat-delete-button"
                                onClick={() => onDelete(message.id)}
                                disabled={isBusy}
                            >
                                {deletingMessageId === message.id
                                    ? "Deleting..."
                                    : "Delete"}
                            </button>
                        </>
                    )}
                </div>

                <time dateTime={message.createdAtUtc}>
                    {new Date(message.createdAtUtc).toLocaleString()}

                    {message.updatedAtUtc && (
                        <span
                            className="channel-chat-edited"
                            title={`Edited ${new Date(message.updatedAtUtc).toLocaleString()}`}
                        >
                            {" "}
                            (edited)
                        </span>
                    )}
                </time>
            </div>

            {isEditing ? (
                <MessageEditForm
                    initialContent={message.content ?? ""}
                    allowEmpty={message.attachments.length > 0}
                    onSave={handleSaveEdit}
                    onCancel={() => setIsEditing(false)}
                />
            ) : (
                message.content && <p>{message.content}</p>
            )}

            {message.attachments?.map((attachment) => (
                <div className="channel-chat-attachment" key={attachment.id}>
                    <MessageAttachmentPreview
                        attachment={attachment}
                        onImageClick={onImageClick}
                    />
                    <span className="channel-chat-attachment-name">
                        {attachment.fileName}
                        {" · "}
                        {formatFileSize(attachment.sizeBytes)}
                    </span>
                </div>
            ))}

            <div className="channel-chat-reactions">
                {message.reactions?.map((reaction) => (
                    <button
                        key={reaction.emoji}
                        type="button"
                        className={`channel-chat-reaction ${
                            reaction.reactedByCurrentUser
                                ? "channel-chat-reaction-own"
                                : ""
                        }`}
                        aria-pressed={reaction.reactedByCurrentUser}
                        onClick={() =>
                            onToggleReaction(message.id, reaction.emoji)
                        }
                    >
                        <span>{reaction.emoji}</span>
                        <span>{reaction.count}</span>
                    </button>
                ))}

                <div className="channel-chat-reaction-picker">
                    {AVAILABLE_REACTIONS.map((emoji) => (
                        <button
                            key={emoji}
                            type="button"
                            className="channel-chat-reaction-add"
                            title={`React with ${emoji}`}
                            aria-label={`React with ${emoji}`}
                            onClick={() =>
                                onToggleReaction(message.id, emoji)
                            }
                        >
                            {emoji}
                        </button>
                    ))}
                </div>
            </div>
        </article>
    );
}
