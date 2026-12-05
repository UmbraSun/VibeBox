// Failover drill client (run by drill.sh in a container on the drill network). One user sends messages
// through the load balancer, until drill.sh creates /out/stop, the way the web client's outbox does: in order, each
// retried with the same ClientMessageId until the server answers. A hub connection follows the channel
// like an open chat: live events, and catch-up from the change feed after every reconnect or resync
// (reloading the history when the feed says so). Writes acked.json and a summary to /out.
import fs from "node:fs";
import crypto from "node:crypto";
import * as signalR from "@microsoft/signalr";

const BASE = process.env.BASE ?? "http://lb";
// About 3 messages/s: below the per-user rate limit (300 requests/min) even if one instance gets them all.
const INTERVAL_MS = 300;
const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));
const log = (...args) => console.log(new Date().toISOString().slice(11, 19), ...args);

let token;

async function api(method, path, body, { auth = true } = {}) {
    const res = await fetch(`${BASE}/api${path}`, {
        method,
        headers: {
            ...(auth ? { Authorization: `Bearer ${token}` } : {}),
            ...(body ? { "Content-Type": "application/json" } : {}),
        },
        body: body ? JSON.stringify(body) : undefined,
        signal: AbortSignal.timeout(10_000),
    });
    const text = await res.text();
    if (!res.ok) throw Object.assign(new Error(`${method} ${path} -> ${res.status} ${text.slice(0, 200)}`), { status: res.status });
    return text ? JSON.parse(text) : null;
}

async function retrying(what, fn) {
    for (let attempt = 1; ; attempt++) {
        try {
            return await fn();
        } catch (error) {
            if (error.status >= 400 && error.status < 500 && ![408, 429].includes(error.status)) throw error;
            if (attempt % 20 === 1) log(`${what} failing:`, error.message);
            await sleep(250);
        }
    }
}

// --- Setup -------------------------------------------------------------------------------------
const email = `drill-${Date.now()}@ha.test`;
const password = crypto.randomBytes(12).toString("base64url") + "Aa1!";
await retrying("register", () => api("POST", "/auth/register", { email, password }, { auth: false }));
token = (await retrying("login", () => api("POST", "/auth/login", { email, password }, { auth: false }))).accessToken;
const space = await retrying("space", () => api("POST", "/spaces", { name: "Failover drill" }));
const channel = await retrying("channel", () => api("POST", `/spaces/${space.id}/channels`, { name: "drill", type: 0 }));
const messagesPath = `/channels/${channel.id}/messages`;
fs.writeFileSync("/out/channel.txt", channel.id);
log(`channel ${channel.id}`);

// --- Open chat: live events plus catch-up -------------------------------------------------------
const seen = new Set();
const stats = { events: 0, catchUps: 0, caughtUp: 0, reloads: 0, reconnects: 0, resyncs: 0 };
let cursor = (await api("GET", `${messagesPath}/changes`)).cursor;
const firstCursor = cursor;

async function reloadHistory() {
    stats.reloads++;
    cursor = (await api("GET", `${messagesPath}/changes`)).cursor;
    let before;
    for (;;) {
        const page = await api("GET", `${messagesPath}?limit=50${before ? `&beforeMessageId=${before}` : ""}`);
        const items = Array.isArray(page) ? page : page.items ?? page.messages ?? [];
        items.forEach((m) => seen.add(m.id));
        if (items.length < 50) return;
        before = items.reduce((oldest, m) => (m.createdAtUtc < oldest.createdAtUtc ? m : oldest)).id;
    }
}

let catchingUp = Promise.resolve();
function catchUp() {
    catchingUp = catchingUp.then(() => retrying("catch-up", async () => {
        stats.catchUps++;
        const changes = await api("GET", `${messagesPath}/changes?since=${encodeURIComponent(cursor)}`);
        if (changes.hasMore) return reloadHistory();
        changes.messages.forEach((m) => { if (!seen.has(m.id)) stats.caughtUp++; seen.add(m.id); });
        cursor = changes.cursor;
    }));
    return catchingUp;
}

const hub = new signalR.HubConnectionBuilder()
    .withUrl(`${BASE}/hubs/messages`, { accessTokenFactory: () => token })
    .withAutomaticReconnect({ nextRetryDelayInMilliseconds: (ctx) => Math.min(30_000, 500 * 2 ** ctx.previousRetryCount) * (0.5 + Math.random() / 2) })
    .withStatefulReconnect()
    .build();
hub.on("MessageCreated", (m) => { stats.events++; seen.add(m.id ?? m.message?.id); });
hub.on("ResyncRequired", () => { stats.resyncs++; catchUp(); });
const subscribe = () => retrying("subscribe", () => hub.invoke("Subscribe", [channel.id], []));
hub.onreconnected(async () => { stats.reconnects++; await subscribe(); catchUp(); });
async function start() {
    await retrying("hub start", () => hub.start());
    await subscribe();
    catchUp();
}
hub.onclose(() => { stats.reconnects++; start(); });
await start();

// --- Sending ------------------------------------------------------------------------------------
const acked = [];
let longestWait = 0;
let longestWaitAt = "";
fs.writeFileSync("/out/sending", "");
for (let n = 1; !fs.existsSync("/out/stop"); n++) {
    const clientMessageId = crypto.randomUUID();
    const firstTry = Date.now();
    const result = await retrying(`send #${n}`, () => api("POST", messagesPath, { content: `drill message ${n}`, clientMessageId }));
    const waited = Date.now() - firstTry;
    if (waited > longestWait) { longestWait = waited; longestWaitAt = new Date(firstTry).toISOString().slice(11, 19); }
    if (waited > 2000) log(`send #${n} acknowledged after ${(waited / 1000).toFixed(1)} s`);
    acked.push({ clientMessageId, id: result.id });
    await sleep(INTERVAL_MS);
}

// Let events and catch-ups settle, then take one last catch-up, as a client does on its next reconnect.
await sleep(5000);
await catchUp();
await catchingUp;
const oldCursor = await api("GET", `${messagesPath}/changes?since=${encodeURIComponent(firstCursor)}`);
await hub.stop();

const missing = acked.filter((m) => !seen.has(m.id)).length;
fs.writeFileSync("/out/acked.json", JSON.stringify(acked));
const summary = {
    acked: acked.length,
    longestSendWaitSeconds: +(longestWait / 1000).toFixed(1),
    longestSendWaitAt: longestWaitAt,
    missingFromClientView: missing,
    firstCursor,
    lastCursor: cursor,
    firstCursorNowReloads: oldCursor.hasMore,
    ...stats,
};
fs.writeFileSync("/out/summary.json", JSON.stringify(summary, null, 2));
log("summary", JSON.stringify(summary));
process.exit(0);
