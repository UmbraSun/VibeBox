import { useCallback, useEffect, useRef } from "react";
import type {
    MessageChangesResponse,
    MessageResponse,
} from "@/api/messagesApi";
import { getRetryDelay } from "@/utils/retryDelay";

/** Well inside the server's 30-day tombstone retention; an older cursor reloads instead. */
const MAX_CURSOR_AGE_MS = 7 * 24 * 60 * 60 * 1000;

interface MessageSyncOptions {
    /** Identifies the chat; a new key starts over and ignores results for the previous one. */
    chatKey: string;
    /** Without `since`, returns only the current cursor. */
    fetchChanges: (since?: string) => Promise<MessageChangesResponse>;
    loadLatest: () => Promise<MessageResponse[]>;
    onLoaded: (messages: MessageResponse[]) => void;
    onChanges: (changes: MessageChangesResponse) => void;
    onError: (error: unknown) => void;
}

interface SyncState {
    chatKey: string;
    cursor: string | null;
    cursorTakenAt: number;
    queue: Promise<void>;
    failures: number;
    retryTimer: ReturnType<typeof setTimeout> | null;
    /** Realtime events applied to this chat so far. */
    eventCount: number;
}

/**
 * Keeps a chat's messages in step with the server (SCALING.md, D3–D5). A full load takes the
 * change cursor before reading history, so nothing written in between is missed; `catchUp` then
 * applies only what changed since the cursor (new, edited, reacted, deleted messages). Loads and
 * catch-ups run one at a time, so a burst of triggers never reorders results, and a failed one
 * is retried with backoff until it succeeds or the chat is closed.
 *
 * A response may be older than events that arrived while it was in flight (a slow or stalled
 * request) and overwrite them. The chat reports each event with `noteEvent`; if any arrived
 * during a load or catch-up, one more catch-up follows, which returns those changes again.
 */
export function useMessageSync(options: MessageSyncOptions) {
    const { chatKey } = options;

    const optionsRef = useRef(options);
    useEffect(() => {
        optionsRef.current = options;
    });

    const activeKeyRef = useRef(chatKey);
    activeKeyRef.current = chatKey;

    const stateRef = useRef<SyncState | null>(null);
    const catchUpRef = useRef<() => Promise<void>>(() => Promise.resolve());

    useEffect(() => () => {
        const state = stateRef.current;
        if (state?.retryTimer) clearTimeout(state.retryTimer);
        stateRef.current = null;
    }, [chatKey]);

    const run = useCallback(
        (operation: (state: SyncState, isCurrent: () => boolean) => Promise<void>) => {
            // Calls from a chat that is no longer open are ignored.
            if (activeKeyRef.current !== chatKey) return Promise.resolve();

            if (stateRef.current?.chatKey !== chatKey) {
                stateRef.current = {
                    chatKey,
                    cursor: null,
                    cursorTakenAt: 0,
                    queue: Promise.resolve(),
                    failures: 0,
                    retryTimer: null,
                    eventCount: 0,
                };
            }

            const state = stateRef.current;
            const isCurrent = () => stateRef.current === state;

            const next = state.queue.then(async () => {
                if (!isCurrent()) return;

                if (state.retryTimer) {
                    clearTimeout(state.retryTimer);
                    state.retryTimer = null;
                }

                const eventCountBefore = state.eventCount;

                try {
                    await operation(state, isCurrent);
                    state.failures = 0;

                    if (isCurrent() && state.eventCount !== eventCountBefore) {
                        void catchUpRef.current();
                    }
                } catch (error: unknown) {
                    if (!isCurrent()) return;

                    optionsRef.current.onError(error);
                    state.retryTimer = setTimeout(
                        () => void catchUpRef.current(),
                        getRetryDelay(state.failures++),
                    );
                }
            });

            state.queue = next;
            return next;
        },
        [chatKey],
    );

    const fullLoad = useCallback(async (state: SyncState, isCurrent: () => boolean) => {
        const { cursor } = await optionsRef.current.fetchChanges();
        const messages = await optionsRef.current.loadLatest();
        if (!isCurrent()) return;

        state.cursor = cursor;
        state.cursorTakenAt = Date.now();
        optionsRef.current.onLoaded(messages);
    }, []);

    /** Replaces the chat with its latest messages. */
    const reload = useCallback(() => run(fullLoad), [run, fullLoad]);

    /** Applies what changed since the last load or catch-up; reloads if that is not possible. */
    const catchUp = useCallback(
        () =>
            run(async (state, isCurrent) => {
                if (!state.cursor || Date.now() - state.cursorTakenAt > MAX_CURSOR_AGE_MS) {
                    await fullLoad(state, isCurrent);
                    return;
                }

                const changes = await optionsRef.current.fetchChanges(state.cursor);
                if (!isCurrent()) return;

                if (changes.hasMore) {
                    await fullLoad(state, isCurrent);
                    return;
                }

                state.cursor = changes.cursor;
                state.cursorTakenAt = Date.now();

                // Also called with no changes, so a recovered chat can clear its error.
                optionsRef.current.onChanges(changes);
            }),
        [run, fullLoad],
    );

    useEffect(() => {
        catchUpRef.current = catchUp;
    }, [catchUp]);

    /** Call whenever a realtime event is applied to this chat. */
    const noteEvent = useCallback(() => {
        const state = stateRef.current;
        if (state?.chatKey === chatKey) state.eventCount += 1;
    }, [chatKey]);

    return { reload, catchUp, noteEvent };
}
