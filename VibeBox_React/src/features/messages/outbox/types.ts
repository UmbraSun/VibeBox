export interface MessageTarget {
    kind: "channel" | "conversation";
    id: string;
}

/**
 * sending: request in flight; waiting: failed temporarily (network, 5xx, 429) and retried
 * automatically; failed: rejected by the server, kept until the user retries or discards it.
 */
export type PendingMessageStatus = "sending" | "waiting" | "failed";

export interface PendingMessage {
    /** Sent with every attempt; the server stores the message once per id. */
    clientMessageId: string;
    userId: string;
    target: MessageTarget;
    content: string;
    replyToMessageId: string | null;
    files: File[];
    createdAt: number;
    status: PendingMessageStatus;
    error: string | null;
    attempts: number;
}

export function getTargetKey(target: MessageTarget): string {
    return `${target.kind}:${target.id}`;
}
