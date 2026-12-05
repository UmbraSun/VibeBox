import {
    HubConnectionBuilder,
    HubConnectionState,
    LogLevel,
    type HubConnection,
    type IRetryPolicy,
} from "@microsoft/signalr";
import { create } from "zustand";
import { refreshAccessToken } from "@/api/apiClient";
import { useAuthStore } from "@/features/auth/store/authStore";
import {
    getCurrentUserId,
    getTokenExpiresAt,
} from "@/features/messages/utils/tokenUtils";
import {
    HUB_EVENT_NAMES,
    type HubEventName,
    type HubEvents,
} from "@/features/realtime/hubEvents";
import { getRetryDelay } from "@/utils/retryDelay";

/**
 * One message hub connection per tab, shared by every component (SCALING.md, D6–D8).
 *
 * - Components subscribe to channels and conversations; subscriptions are reference-counted and
 *   sent in batches, and all of them are sent again after every reconnect.
 * - The connection never gives up: automatic reconnect retries forever with backoff and jitter,
 *   a failed start is retried the same way, and coming back online or to the tab retries at once.
 * - Stateful reconnect replays what a short drop missed; after a longer one, each subscriber's
 *   `onReady` runs again so it can catch up over HTTP.
 */

export type RealtimeStatus = "offline" | "connecting" | "connected" | "reconnecting";

interface RealtimeState {
    status: RealtimeStatus;
    /** Incremented each time the hub is connected and every subscription is active again. */
    connectedVersion: number;
}

export const useRealtimeStore = create<RealtimeState>(() => ({
    status: "offline",
    connectedVersion: 0,
}));

export interface SubscriptionTarget {
    channelIds?: readonly string[];
    conversationIds?: readonly string[];
}

interface Subscription {
    keys: string[];
    onReady: () => void;
}

interface SubscriptionResult {
    rejectedChannelIds: string[];
    rejectedConversationIds: string[];
}

/** Matches MessageHub.MaxSubscriptionIds on the server. */
const MAX_IDS_PER_CALL = 500;
/**
 * A subscription call that has not completed by then is treated as failed and the connection is
 * started over: under overload, an invocation can stay pending on a connection that looks healthy.
 */
const INVOKE_TIMEOUT_MS = 15_000;
/** Refresh the access token this long before it expires, so a (re)connect is not refused. */
const TOKEN_REFRESH_MARGIN_MS = 60_000;
/**
 * Sent by the server when events may have been lost without the connection dropping (the server's
 * Redis backplane was unreachable): subscribers catch up as after a reconnect.
 */
const RESYNC_REQUIRED_EVENT = "ResyncRequired";

const retryPolicy: IRetryPolicy = {
    // Never returns null: the first retry is immediate, then backoff with jitter up to 30 s.
    nextRetryDelayInMilliseconds: ({ previousRetryCount }) =>
        previousRetryCount === 0 ? 0 : getRetryDelay(previousRetryCount - 1),
};

const handlers = new Map<HubEventName, Set<(payload: never) => void>>();
const subscriptions = new Set<Subscription>();
const refCounts = new Map<string, number>();
const pendingAdds = new Set<string>();
const pendingRemoves = new Set<string>();
const awaitingReady = new Set<Subscription>();

let connection: HubConnection | null = null;
let connectedUserId: string | null = null;
/** True once the current connection has been sent every subscription. */
let isReady = false;
let startAttempt = 0;
let startTimer: ReturnType<typeof setTimeout> | null = null;
let restartImmediately = false;
let isFlushScheduled = false;

function setStatus(status: RealtimeStatus) {
    useRealtimeStore.setState({ status });
}

function markConnected() {
    useRealtimeStore.setState((state) => ({
        status: "connected",
        connectedVersion: state.connectedVersion + 1,
    }));
}

async function getAccessToken(): Promise<string> {
    const { accessToken } = useAuthStore.getState();
    const expiresAt = getTokenExpiresAt(accessToken);

    if (accessToken && expiresAt !== null && expiresAt - Date.now() < TOKEN_REFRESH_MARGIN_MS) {
        // A failure here fails this attempt, which is retried; only a rejected token signs out.
        return refreshAccessToken();
    }

    return accessToken ?? "";
}

function toKeys(target: SubscriptionTarget): string[] {
    return [
        ...(target.channelIds ?? []).map((id) => `channel:${id.toLowerCase()}`),
        ...(target.conversationIds ?? []).map((id) => `conversation:${id.toLowerCase()}`),
    ];
}

function withTimeout<T>(promise: Promise<T>, ms: number, message: string): Promise<T> {
    let timer: ReturnType<typeof setTimeout> | undefined;
    const timeout = new Promise<never>((_, reject) => {
        timer = setTimeout(() => reject(new Error(message)), ms);
    });

    return Promise.race([promise, timeout]).finally(() => clearTimeout(timer));
}

async function invokeForKeys(
    target: HubConnection,
    method: "Subscribe" | "Unsubscribe",
    keys: string[],
) {
    for (let start = 0; start < keys.length; start += MAX_IDS_PER_CALL) {
        const channelIds: string[] = [];
        const conversationIds: string[] = [];

        for (const key of keys.slice(start, start + MAX_IDS_PER_CALL)) {
            const [kind, id] = key.split(":");
            (kind === "channel" ? channelIds : conversationIds).push(id);
        }

        const result = await withTimeout(
            target.invoke<SubscriptionResult | undefined>(method, channelIds, conversationIds),
            INVOKE_TIMEOUT_MS,
            `${method} did not complete`,
        );

        if (result && (result.rejectedChannelIds.length || result.rejectedConversationIds.length)) {
            console.warn("[Realtime] Subscriptions rejected (no access)", result);
        }
    }
}

function notifyReady(subscription: Subscription) {
    if (!subscriptions.has(subscription)) return;

    try {
        subscription.onReady();
    } catch (error: unknown) {
        console.error("[Realtime] Subscriber failed to resynchronise", error);
    }
}

/** Sends every subscription to a freshly (re)connected hub, then lets subscribers catch up. */
async function resubscribe(target: HubConnection) {
    isReady = false;
    pendingAdds.clear();
    pendingRemoves.clear();
    awaitingReady.clear();

    const ready = [...subscriptions];

    try {
        await invokeForKeys(target, "Subscribe", [...refCounts.keys()]);
    } catch (error: unknown) {
        if (target !== connection) return;

        // Start over on a clean connection rather than run with missing subscriptions.
        console.warn("[Realtime] Unable to subscribe; reconnecting", error);
        void target.stop();
        return;
    }

    if (target !== connection) return;

    isReady = true;
    startAttempt = 0;
    markConnected();
    ready.forEach(notifyReady);
    scheduleFlush();
}

function scheduleFlush() {
    if (isFlushScheduled) return;
    isFlushScheduled = true;

    queueMicrotask(() => {
        isFlushScheduled = false;
        void flush();
    });
}

/** Sends subscription changes made while connected; while disconnected, `resubscribe` covers them. */
async function flush() {
    const target = connection;
    if (!target || !isReady) return;

    const removes = [...pendingRemoves];
    const adds = [...pendingAdds];
    const ready = [...awaitingReady];
    pendingRemoves.clear();
    pendingAdds.clear();
    awaitingReady.clear();

    try {
        if (removes.length > 0) await invokeForKeys(target, "Unsubscribe", removes);
        if (adds.length > 0) await invokeForKeys(target, "Subscribe", adds);
    } catch (error: unknown) {
        // Either the connection dropped mid-call, and the reconnect subscribes everything again, or the
        // call failed or hung on a live connection: then start over rather than run with missing groups.
        console.warn("[Realtime] Unable to update subscriptions; reconnecting", error);
        if (target === connection && target.state === HubConnectionState.Connected) void target.stop();
        return;
    }

    if (target === connection) ready.forEach(notifyReady);
}

function scheduleStart(delay: number) {
    if (startTimer) clearTimeout(startTimer);
    startTimer = setTimeout(() => void start(), delay);
}

async function start() {
    if (startTimer) {
        clearTimeout(startTimer);
        startTimer = null;
    }

    const target = connection;
    if (!target || target.state !== HubConnectionState.Disconnected) return;

    setStatus("connecting");

    try {
        await target.start();
    } catch (error: unknown) {
        if (target !== connection) return;

        console.warn("[Realtime] Unable to connect; retrying", error);
        setStatus("offline");
        scheduleStart(getRetryDelay(startAttempt++));
        return;
    }

    if (target === connection) await resubscribe(target);
}

/** Skips the remaining backoff when the browser is back online or the tab is visible again. */
function retryNow() {
    const target = connection;
    if (!target) return;

    if (target.state === HubConnectionState.Disconnected) {
        void start();
    } else if (target.state === HubConnectionState.Reconnecting) {
        restartImmediately = true;
        void target.stop();
    }
}

function createConnection(hubUrl: string): HubConnection {
    const target = new HubConnectionBuilder()
        .withUrl(hubUrl, { accessTokenFactory: getAccessToken })
        .withAutomaticReconnect(retryPolicy)
        .withStatefulReconnect()
        .configureLogging(LogLevel.Warning)
        .build();

    for (const name of HUB_EVENT_NAMES) {
        target.on(name, (payload: never) => {
            handlers.get(name)?.forEach((handler) => {
                try {
                    handler(payload);
                } catch (error: unknown) {
                    console.error(`[Realtime] ${name} handler failed`, error);
                }
            });
        });
    }

    target.on(RESYNC_REQUIRED_EVENT, () => {
        // Not ready yet: the subscribe in progress ends with the same catch-up.
        if (target !== connection || !isReady) return;

        markConnected();
        [...subscriptions].forEach(notifyReady);
    });

    target.onreconnecting(() => {
        if (target !== connection) return;

        isReady = false;
        setStatus("reconnecting");
    });

    target.onreconnected(() => {
        if (target === connection) void resubscribe(target);
    });

    target.onclose(() => {
        if (target !== connection) return;

        isReady = false;
        setStatus("offline");
        scheduleStart(restartImmediately ? 0 : getRetryDelay(startAttempt++));
        restartImmediately = false;
    });

    return target;
}

function handleAuthChange(accessToken: string | null) {
    const userId = getCurrentUserId(accessToken);
    if (userId === connectedUserId) return;

    connectedUserId = userId;

    const previous = connection;
    connection = null;
    isReady = false;
    startAttempt = 0;

    if (startTimer) {
        clearTimeout(startTimer);
        startTimer = null;
    }

    if (previous) void previous.stop();

    setStatus("offline");
    if (!userId) return;

    const hubUrl = import.meta.env.VITE_MESSAGE_HUB_URL;

    if (!hubUrl) {
        console.error("[Realtime] VITE_MESSAGE_HUB_URL is not configured.");
        return;
    }

    connection = createConnection(hubUrl);
    void start();
}

/**
 * Subscribes to the events of the given channels and conversations. `onReady` runs once the
 * server has the subscription and again after every reconnect that lost it: the moment to load
 * or catch up on state. A target without ids just tracks the connection (user-level events).
 * Returns the function that releases the subscription.
 */
export function subscribe(target: SubscriptionTarget, onReady: () => void): () => void {
    const subscription: Subscription = { keys: toKeys(target), onReady };
    subscriptions.add(subscription);
    awaitingReady.add(subscription);

    for (const key of subscription.keys) {
        const count = (refCounts.get(key) ?? 0) + 1;
        refCounts.set(key, count);

        if (count === 1 && !pendingRemoves.delete(key)) pendingAdds.add(key);
    }

    scheduleFlush();

    return () => {
        if (!subscriptions.delete(subscription)) return;
        awaitingReady.delete(subscription);

        for (const key of subscription.keys) {
            const count = (refCounts.get(key) ?? 1) - 1;

            if (count > 0) {
                refCounts.set(key, count);
                continue;
            }

            refCounts.delete(key);
            if (!pendingAdds.delete(key)) pendingRemoves.add(key);
        }

        scheduleFlush();
    };
}

/** Registers a handler for a hub event; returns the function that removes it. */
export function onHubEvent<TName extends HubEventName>(
    name: TName,
    handler: (payload: HubEvents[TName]) => void,
): () => void {
    let set = handlers.get(name);

    if (!set) {
        set = new Set();
        handlers.set(name, set);
    }

    const stored = handler as (payload: never) => void;
    set.add(stored);

    return () => {
        set.delete(stored);
    };
}

handleAuthChange(useAuthStore.getState().accessToken);
useAuthStore.subscribe((state) => handleAuthChange(state.accessToken));

window.addEventListener("online", retryNow);
document.addEventListener("visibilitychange", () => {
    if (document.visibilityState === "visible") retryNow();
});
