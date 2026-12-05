import axios from "axios";
import { create } from "zustand";
import { apiClient } from "@/api/apiClient";
import { useAuthStore } from "@/features/auth/store/authStore";
import { getCurrentUserId } from "@/features/messages/utils/tokenUtils";
import { outboxDb } from "@/features/messages/outbox/outboxDb";
import {
    getTargetKey,
    type MessageTarget,
    type PendingMessage,
} from "@/features/messages/outbox/types";
import { getErrorMessage } from "@/utils/getErrorMessage";
import { getRetryDelay } from "@/utils/retryDelay";

interface OutboxState {
    items: PendingMessage[];
    /** Incremented per target each time one of its messages is delivered, so open chats can refresh. */
    deliveredVersion: Record<string, number>;
    enqueue: (
        target: MessageTarget,
        content: string,
        replyToMessageId: string | null,
        files: File[],
    ) => Promise<void>;
    retry: (clientMessageId: string) => void;
    discard: (clientMessageId: string) => Promise<void>;
}

/**
 * Queue of messages the user has written but the server has not acknowledged. Messages are sent one
 * at a time in the order written; each attempt carries the same client message id, so a retry after
 * an ambiguous failure never creates a duplicate. Temporary failures are retried with backoff and
 * as soon as the browser reports it is online again.
 */
export const useOutboxStore = create<OutboxState>((set) => ({
    items: [],
    deliveredVersion: {},

    async enqueue(target, content, replyToMessageId, files) {
        const userId = getCurrentUserId(useAuthStore.getState().accessToken);
        if (!userId) throw new Error("You are not signed in.");

        const item: PendingMessage = {
            clientMessageId: crypto.randomUUID(),
            userId,
            target,
            content,
            replyToMessageId,
            files,
            createdAt: Date.now(),
            status: "waiting",
            error: null,
            attempts: 0,
        };

        await outboxDb.put(item);
        set((state) => ({ items: [...state.items, item] }));
        void flush();
    },

    retry(clientMessageId) {
        update(clientMessageId, { status: "waiting", error: null, attempts: 0 });
        void flush();
    },

    async discard(clientMessageId) {
        await outboxDb.remove(clientMessageId);
        set((state) => ({
            items: state.items.filter((item) => item.clientMessageId !== clientMessageId),
        }));
    },
}));

function update(clientMessageId: string, changes: Partial<PendingMessage>) {
    let updated: PendingMessage | undefined;

    useOutboxStore.setState((state) => ({
        items: state.items.map((item) => {
            if (item.clientMessageId !== clientMessageId) return item;
            updated = { ...item, ...changes };
            return updated;
        }),
    }));

    // Persist everything except the transient "sending" state, which is reset on reload anyway.
    if (updated && updated.status !== "sending") {
        void outboxDb.put(updated);
    }
}

function post(item: PendingMessage) {
    const base = item.target.kind === "channel"
        ? `/channels/${item.target.id}/messages`
        : `/conversations/${item.target.id}/messages`;

    if (item.files.length === 0) {
        return apiClient.post(base, {
            content: item.content,
            replyToMessageId: item.replyToMessageId,
            clientMessageId: item.clientMessageId,
        });
    }

    const form = new FormData();
    if (item.content) form.append("content", item.content);
    if (item.replyToMessageId) form.append("replyToMessageId", item.replyToMessageId);
    form.append("clientMessageId", item.clientMessageId);
    item.files.forEach((file) => form.append("files", file));

    return apiClient.post(`${base}/attachments`, form);
}

/** Network errors, timeouts, server errors and rate limiting are worth retrying; other 4xx are final. */
function isTemporaryFailure(error: unknown): boolean {
    if (!axios.isAxiosError(error)) return false;

    const status = error.response?.status;
    return status === undefined || status === 408 || status === 429 || status >= 500;
}

let isFlushing = false;
let retryTimer: ReturnType<typeof setTimeout> | null = null;

async function flush() {
    if (isFlushing) return;
    isFlushing = true;

    if (retryTimer) {
        clearTimeout(retryTimer);
        retryTimer = null;
    }

    try {
        for (;;) {
            const item = useOutboxStore.getState().items.find(
                (candidate) => candidate.status === "waiting",
            );
            if (!item) return;

            update(item.clientMessageId, { status: "sending" });

            try {
                await post(item);
                await outboxDb.remove(item.clientMessageId);

                const key = getTargetKey(item.target);
                useOutboxStore.setState((state) => ({
                    items: state.items.filter(
                        (candidate) => candidate.clientMessageId !== item.clientMessageId,
                    ),
                    deliveredVersion: {
                        ...state.deliveredVersion,
                        [key]: (state.deliveredVersion[key] ?? 0) + 1,
                    },
                }));
            } catch (error: unknown) {
                if (!isTemporaryFailure(error)) {
                    update(item.clientMessageId, {
                        status: "failed",
                        error: getErrorMessage(error, "The message was rejected."),
                    });
                    continue;
                }

                // Keep the order: nothing later is sent before this one; try again after a backoff.
                const attempts = item.attempts + 1;
                update(item.clientMessageId, {
                    status: "waiting",
                    error: getErrorMessage(error, "Waiting for the connection."),
                    attempts,
                });

                retryTimer = setTimeout(() => void flush(), getRetryDelay(attempts));
                return;
            }
        }
    } finally {
        isFlushing = false;
    }
}

async function loadForUser(accessToken: string | null) {
    const userId = getCurrentUserId(accessToken);

    if (!userId) {
        useOutboxStore.setState({ items: [] });
        return;
    }

    try {
        const stored = await outboxDb.getAll(userId);
        useOutboxStore.setState({
            // An attempt interrupted by a reload may or may not have been saved; retrying is safe.
            items: stored.map((item) =>
                item.status === "sending" ? { ...item, status: "waiting" } : item,
            ),
        });
        void flush();
    } catch (error: unknown) {
        console.error("[Outbox] Unable to load pending messages", error);
    }
}

let loadedUserId: string | null | undefined;

function handleAuthChange(accessToken: string | null) {
    const userId = getCurrentUserId(accessToken);
    if (userId === loadedUserId) return;

    loadedUserId = userId;
    void loadForUser(accessToken);
}

handleAuthChange(useAuthStore.getState().accessToken);
useAuthStore.subscribe((state) => handleAuthChange(state.accessToken));

window.addEventListener("online", () => void flush());
