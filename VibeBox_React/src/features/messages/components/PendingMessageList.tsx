import { useMemo } from "react";
import { useOutboxStore } from "@/features/messages/outbox/outboxStore";
import { getTargetKey, type MessageTarget } from "@/features/messages/outbox/types";

interface PendingMessageListProps {
    target: MessageTarget;
}

const STATUS_TEXT = {
    sending: "Sending…",
    waiting: "Waiting for connection — will retry",
    failed: "Not sent",
} as const;

/** Messages of this chat that the server has not acknowledged yet, with their delivery state. */
export function PendingMessageList({ target }: PendingMessageListProps) {
    const items = useOutboxStore((state) => state.items);
    const retry = useOutboxStore((state) => state.retry);
    const discard = useOutboxStore((state) => state.discard);

    const key = getTargetKey(target);
    const pending = useMemo(
        () => items.filter((item) => getTargetKey(item.target) === key),
        [items, key],
    );

    if (pending.length === 0) return null;

    return (
        <ul className="pending-messages" aria-label="Messages not sent yet">
            {pending.map((item) => (
                <li
                    key={item.clientMessageId}
                    className={`pending-message pending-message--${item.status}`}
                >
                    {item.content && <p className="pending-message__content">{item.content}</p>}

                    {item.files.length > 0 && (
                        <p className="pending-message__files">
                            📎 {item.files.map((file) => file.name).join(", ")}
                        </p>
                    )}

                    <div className="pending-message__status">
                        <span>
                            {STATUS_TEXT[item.status]}
                            {item.status === "failed" && item.error ? `: ${item.error}` : ""}
                        </span>

                        {item.status !== "sending" && (
                            <>
                                <button type="button" onClick={() => retry(item.clientMessageId)}>
                                    Retry now
                                </button>
                                <button
                                    type="button"
                                    onClick={() => void discard(item.clientMessageId)}
                                >
                                    Discard
                                </button>
                            </>
                        )}
                    </div>
                </li>
            ))}
        </ul>
    );
}
