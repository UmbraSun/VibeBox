import { useCallback, useEffect, useRef, useState } from "react";
import { useOutboxStore } from "@/features/messages/outbox/outboxStore";
import { getTargetKey, type MessageTarget } from "@/features/messages/outbox/types";

/**
 * Sends messages of one chat through the outbox: the composer is free as soon as the message is
 * queued, and `onDelivered` runs whenever one of this chat's messages reaches the server.
 */
export function useOutboxSend(target: MessageTarget, onDelivered: () => void) {
    const enqueue = useOutboxStore((state) => state.enqueue);
    const deliveredVersion = useOutboxStore(
        (state) => state.deliveredVersion[getTargetKey(target)] ?? 0,
    );
    const [isSending, setIsSending] = useState(false);

    const onDeliveredRef = useRef(onDelivered);
    useEffect(() => {
        onDeliveredRef.current = onDelivered;
    }, [onDelivered]);

    useEffect(() => {
        if (deliveredVersion > 0) onDeliveredRef.current();
    }, [deliveredVersion]);

    const send = useCallback(
        async (content: string, replyToMessageId: string | null | undefined, files: File[]) => {
            setIsSending(true);

            try {
                await enqueue(target, content.trim(), replyToMessageId ?? null, files);
            } finally {
                setIsSending(false);
            }
        },
        [enqueue, target],
    );

    const sendMessage = useCallback(
        async (content: string, replyToMessageId?: string | null) => {
            if (content.trim()) await send(content, replyToMessageId, []);
        },
        [send],
    );

    const sendAttachments = useCallback(
        async (files: File[], content?: string, replyToMessageId?: string | null) => {
            if (files.length > 0) await send(content ?? "", replyToMessageId, files);
        },
        [send],
    );

    return { sendMessage, sendAttachments, isSending };
}
