import type { MessageSearchResult } from "@/api/searchApi";
import { UserAvatar } from "@/features/profile/components/UserAvatar";
import { highlightMatches } from "@/features/search/utils/highlight";

interface MessageSearchItemProps {
    message: MessageSearchResult;
    words: string[];
    onOpen: (message: MessageSearchResult) => void;
}

function describeLocation(message: MessageSearchResult): string {
    if (message.channelName) {
        return `#${message.channelName} · ${message.spaceName ?? ""}`;
    }

    return message.conversationName ?? "Conversation";
}

export function MessageSearchItem({ message, words, onOpen }: MessageSearchItemProps) {
    return (
        <button
            type="button"
            className="search-item search-item--message"
            onClick={() => onOpen(message)}
        >
            <UserAvatar
                displayName={message.senderDisplayName}
                avatarId={message.senderAvatarId}
                size="small"
            />

            <span className="search-item__body">
                <span className="search-item__meta">
                    <strong>{message.senderDisplayName}</strong>
                    <span>{describeLocation(message)}</span>
                    <time dateTime={message.createdAtUtc}>
                        {new Date(message.createdAtUtc).toLocaleDateString()}
                    </time>
                </span>

                <span className="search-item__content">
                    {highlightMatches(message.content ?? "", words).map((part, index) =>
                        part.isMatch ? <mark key={index}>{part.text}</mark> : part.text,
                    )}
                </span>
            </span>
        </button>
    );
}
