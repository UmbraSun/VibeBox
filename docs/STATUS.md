# VibeBox — Project Status

## Current status

The core functionality of the platform has been implemented. The project is currently in the phase of verifying integrations, finalizing user scenarios, and preparing for further development.

### Implemented

- Authorization with JWT Access and Refresh Tokens.
- Managing spaces, members, and channels.
- Text and voice channels.
- Individual and group conversations.
- Sending, receiving, editing, and deleting messages.
- Replies to messages.
- Reactions to messages.
- Message history pagination.
- Tracking read and unread messages.
- Real-time updates via SignalR.
- Notifications for mentions, replies, and being added to a space or group conversation, with read/unread state and real-time delivery.
- Loading and displaying attachments.
- Checking the types, sizes, and content of uploaded files.
- Storing media files in S3-compatible Object Storage.
- Streaming files without loading them entirely into memory.
- Checking access to attachments.
- Storage-based deletion outbox with retries, locking, and protection against concurrent processing.
- Basic LiveKit integration on the backend.
- LiveKit video calls on the frontend (audited and manually verified): device preview before joining, selected devices applied in the call, adaptive stream and dynacast for group calls, explicit handling of disconnect reasons and media device failures, LiveKit bundle loaded on demand.
- Legacy WebRTC/SignalR call signaling removed from the frontend.
- User profiles: display name, avatar, and password change.
- Search across messages, channels, and spaces the user can access.

## Future development plan

The stages are listed in the recommended order. Before carrying out each task, you should check the current state of the code to avoid duplicating work that has already been done.

### 1. Ending and verifying video calls — completed

The frontend LiveKit integration was audited, fixed, and manually verified: device preview, camera/microphone toggling, one-on-one and group calls, disconnects, connection recovery, and error states. Legacy WebRTC components were removed.

### 2. Finalizing Messaging Functionality

Completed and manually verified:

- Message editing in channels and conversations (author only; text may be cleared only if attachments remain), with an "(edited)" marker and a `MessageUpdated` real-time event.
- Consistency: edits update reply previews; deletes detach replies on the client as on the server (`SET NULL`), cascade reactions, and queue attachment deletion via the outbox; the composer drops a reply target that was deleted.
- Access checks for edit/delete share one ownership check (`OwnMessageAccessor`); all message operations were audited for membership checks.
- Invalid reaction and empty conversation message requests now return 400 instead of 500.

Known limitation (fixed in stage 8 C by catch-up sync): in conversations, a message deleted while the client was disconnected remained visible until the chat was reloaded.

### 3. Notifications

Completed and manually verified:

- Types: `Mention` (`@name`, where name is the email local part of a current member of the space/conversation), `Reply` (to your message), `AddedToSpace`, `AddedToConversation` (group creation or member addition). A reply that also mentions its recipient yields one `Reply`. The sender is never notified. Ordinary new messages are not notified: conversations already have unread counters.
- Storage: `notifications` table; deleting the related message, channel, space, or conversation cascades to its notifications.
- Read state: mark one or all as read; lists and counters only include notifications whose space/conversation the user can still access.
- Delivery: the `NotificationsChanged` SignalR event is sent to affected users after saving; the client refetches. UI: bell with unread badge in the dashboard header; clicking a notification opens its channel, space, or conversation.

Not covered (by decision, revisit if needed): mentions added by editing a message; scrolling to the exact message when opening a notification.

### 4. Reliability and Performance

Measured against a separate inflated database (60 users, ~812k messages, 1,000 SignalR connections) with throwaway Node scripts; no test projects were added. Completed and manually verified:

- Writes: ~1,000 channel and ~1,300 conversation messages/s at concurrency 20 (p95 ~30 ms). All history, conversation list, unread and notification reads p95 ≤ 52 ms.
- Deep pagination (confirmed bottleneck, fixed): the keyset cursor predicate now carries a redundant `CreatedAtUtc <= cursor` bound so PostgreSQL seeks the `(…, CreatedAtUtc)` index instead of scanning from the newest row: 202 ms → 0.1 ms for channel and conversation history and notifications.
- Realtime (confirmed bottleneck, fixed): every `MessageCreated` made each viewer refetch the latest 50 messages, so 100 viewers at 10 msg/s pushed sends to 2.1 s and 300 viewers lost half the events. The event now carries the full message, built once on the server, and clients upsert it. 1,000 viewers at 10 msg/s: all events delivered, delivery p95 53 ms, send p95 44 ms.
- Security: members removed from a space, removed from a conversation, or leaving it are evicted from the corresponding SignalR groups immediately (they previously kept receiving events until reconnecting).
- Files: 60 concurrent uploads (786 MB, images and 50 MB videos) and 120 downloads completed without errors or size mismatches; API memory peaked ~45 MB above baseline, confirming streaming.
- Outbox: duplicate "deleted" log line removed.

Known limitations (by decision, revisit when needed):

- ~~The hub connection registry used for eviction is in-memory, valid for a single API instance.~~ Fixed in stage 8 D: evictions are broadcast to every instance over Redis.
- ~~With several API instances, an outbox worker that loses a claim race waits one poll interval (5 s).~~ Fixed in stage 8 D (`SKIP LOCKED` claim). Failed deletions still retry indefinitely with backoff capped at 60 minutes.
- Not yet exercised: outbox processing under concurrent workers and stale lock recovery with injected storage failures.

### 5. Preparation for Deployment

Target: one Docker Compose stack on a VPS, using built-in ASP.NET Core features only (no new packages). See [DEPLOYMENT.md](DEPLOYMENT.md). Completed and verified:

- Stack (`deploy/`): Caddy (serves the React build, proxies `/api`, `/hubs`, `/health`, automatic HTTPS, HSTS and security headers), API, PostgreSQL 18, RustFS with a one-shot bucket initializer; LiveKit stays external (LiveKit Cloud). Dockerfiles for the API (non-root, multi-stage) and the client.
- Configuration: `appsettings.Production.json` (JSON console logs); secrets only in the server's `deploy/.env`, passed as environment variables; the API fails at startup on a JWT key shorter than 32 bytes.
- HTTPS and proxy: TLS terminates at Caddy; the API trusts forwarded headers and redirects to HTTPS only in Development.
- CORS: same origin in production; extra origins from `Cors:AllowedOrigins`, defaulting to the Vite dev server in Development.
- Rate limiting: per user/IP global limit, stricter limits for auth endpoints and uploads, `429` with `Retry-After`.
- Health checks: `/health/live` and `/health/ready` (PostgreSQL and object storage).
- Logging and monitoring: structured JSON logs with rotation; expected 4xx exceptions no longer logged as errors; container restart policies; external uptime monitoring of `/health/ready`.
- Backups: daily `pg_dump` script with retention, documented restore, attachment volume backup guidance.

### 6. Further Platform Development

Once the core stages are complete, the following may be considered:

- User profile editing and account settings — completed and manually verified:
  - Display name (defaults to the email local part, backfilled for existing users by the `AddUserProfile` migration) shown instead of emails in messages, replies, members, conversations, notifications, user search, and LiveKit participant names. `@mentions` keep using the email local part, shown in the profile and member list.
  - Avatar: PNG/JPEG/WebP up to 2 MB with signature check; each upload gets a new id, the previous object is deleted via the outbox; served anonymously at `/api/avatars/{id}` with a one-year cache, since image tags cannot send the bearer token and the id is unguessable.
  - Password change: verifies the current password, revokes all other sessions' refresh tokens, and returns new tokens for the current session; rate-limited like the auth endpoints.
  - UI: profile button in the dashboard header opens a dialog with avatar, display name, and password sections.
  - Validation errors now include a readable `error` message (shown by the client) next to the per-field `errors`.
  - Not covered (revisit if needed): other users see profile changes after their next data load (no realtime push).
- Searching for users, messages, and spaces — implemented, pending manual verification:
  - Header search box (debounced, at least 2 characters) with results grouped into spaces, channels, and messages; clicking a result opens it the same way notifications do. People search remains in the direct-messages panel.
  - Messages: PostgreSQL full-text search with the `simple` configuration (no stemming, works for mixed Russian/English), every word required, word-prefix matching; newest first, paged by cursor; matches highlighted in a snippet. Only channels of the user's spaces and the user's conversations are searched.
  - Index: GIN expression index on `to_tsvector('simple', "Content")` (migration `AddMessageSearchIndex`), chosen over a stored column so message reads do not load a tsvector.
  - Spaces and channels: case-insensitive name match among the user's spaces, with LIKE wildcards escaped.
  - Measured on ~812k messages: specific terms 3–45 ms; a term present in nearly every message ~250 ms (all matches must be collected and sorted to return the newest 20).
  - Not covered (revisit if needed): scrolling to the matched message after opening it.
- Expanded management of members and roles.
- Enhanced user experience for video calls, including calls from direct and group conversations.
- Improved handling of media files and previews.
- Additional privacy settings.
- Options for managing sessions and active devices.

The specific sequence of these tasks will be determined by project priorities and feedback gathered from platform usage.

## Deferred Technologies and Solutions

Do not implement prematurely without a proven need:

- **Redis** — used only as the SignalR backplane and for hub evictions (stage 8 D; see [SCALING.md](SCALING.md), D12). Redis as a cache remains deferred until a measurable need arises.
- **Kafka** — unless current event-handling mechanisms prove insufficient. Stage 8 recovers missed realtime events by catch-up sync instead of guaranteed delivery (SCALING.md, D3).
- **Dedicated queues and workers** — unless the existing background processing architecture can no longer handle the load.
- **FFmpeg** — unless a need arises for transcoding, thumbnail generation, or video processing.
- **Additional scaling infrastructure** — pending the results of load testing.

### 7. Code Base Refactoring — completed

Behavior-preserving cleanup, verified by build, the realtime event capture (identical to the pre-refactor baseline), and the profile and search checks:

- Removed unused projects (`BuildingBlocks`, `Contracts`), an unused model, and the unused Mapster packages.
- One unit of work: repositories no longer save; handlers commit through `IApplicationDbContext`.
- `SpaceAccessGuard` replaces eight copies of the channel/space membership check.
- Request models moved to `Api/Contracts` (a duplicate removed); space, member, channel, and LiveKit responses are built in Application, not in controllers.
- Realtime events moved from controllers into handlers via `IRealtimeEventPublisher`; event names and payloads are unchanged. A failed push is now logged instead of returning 500 after the change was saved.
- Frontend: one shared `getErrorMessage` (server error text is now shown in more places); `DirectMessagesSection` split into a list item and a group creation form.

Not done (by decision): merging `useChannelMessages` and `useConversationMessages`. They share mutations but differ in pagination, refresh throttling, and stale-response guards, so merging them is a redesign rather than a cleanup.

### 8. Scalability and Fault Tolerance — implemented (A–E), pending manual verification

Goal: an acknowledged message or conversation change is never lost; an unacknowledged one is retried without duplicates; clients on unstable networks recover on their own to the correct state; the API scales by adding instances. The reasoning behind each step (D1–D16) is in [SCALING.md](SCALING.md). Steps are in the recommended order; each ends with a measurement or a restore/failure drill, not only a build.

**A. Durability of acknowledged data — implemented, restore drill passed**

1. Continuous PostgreSQL WAL archiving to off-host object storage, with point-in-time recovery and a restore drill; `pg_dump` remains a second copy. Target: at most about 1 minute lost if the host is lost, instead of up to 24 hours (D9).
2. Continuous off-host mirroring of the attachment bucket; database and file restore documented together (D11).

   Done: pgBackRest 2.58 in a custom PostgreSQL 18 image (asynchronous WAL archiving, `archive_timeout` 60 s, weekly full and daily differential backups, four weeks of retention, AES-256 encryption) and an encrypted rclone mirror of the attachments every 5 minutes, both to one off-host S3 bucket configured in `.env`. `deploy/drill/drill.sh` destroys the database and attachment volumes and restores them: 1,000 of 1,000 rows written after the last base backup came back through `archive_timeout` alone, and so did the attachment. Procedures are in [DEPLOYMENT.md](DEPLOYMENT.md). Still to do on the server: create the off-host bucket and fill in the `BACKUP_*` settings.

**B. No silent loss of unacknowledged messages — implemented, pending manual verification**

3. Idempotent sends: a client-generated `ClientMessageId` with a unique index per sender; a retry returns the existing message; uploads check before storing objects (D2).
4. A client send queue in IndexedDB with "sending" and "failed — retry" states, retried after reconnecting, removed only on success or a definite rejection (D2).

   Done: `ClientMessageId` with a filtered unique index per sender (migration `AddMessageClientMessageId`); a retry returns the stored message after the usual access checks; a concurrent duplicate is detected through the unique index; uploads are checked before any file is stored; the same id in another chat returns 409. Verified against the perf API: sequential and 8 concurrent retries stored once, upload retries stored once with one attachment, other senders unaffected, sends without an id unchanged. Client: the outbox (`features/messages/outbox`) sends text and files in order, keeps them in IndexedDB across reloads, retries temporary failures (network, 5xx, 408, 429) with backoff and jitter and when the browser comes back online, and shows unsent messages under the chat with Retry and Discard. To verify manually: send while the API is stopped, reload with a pending message, and get a rejected send (e.g. too long).

**C. Unstable networks (SignalR) — implemented, pending manual verification**

5. One shared hub connection per tab, with reference-counted subscriptions and a single `Subscribe(ids[])` call instead of sequential joins (D6).
6. Reconnect that never gives up: exponential backoff with jitter, immediate retry on `online` and when the tab becomes visible, access token refreshed before reconnecting, connection state visible in the UI (D7).
7. Catch-up sync after every (re)connect: tombstones for deleted messages and a transaction-id change cursor per channel and conversation, plus a refetch of the conversation list. This fixes the stage 2 limitation (deleted messages staying visible) (D3–D5).
8. Stateful reconnect for short drops; keep-alive and timeout tuning; detailed hub errors only in Development; a per-user connection cap (D8).
9. Test with injected faults: clients dropping and reconnecting in a loop, packet loss, and an API restart mid-test; every client must converge to the database state.

   Done:
   - **Shared connection.** One hub connection per tab (`features/realtime`), with reference-counted subscriptions. `Subscribe`/`Unsubscribe` take id arrays and replace `JoinChannel`/`JoinConversation`; the hub returns ids the user cannot access.
   - **Reconnect.** Retries forever with backoff and jitter, retries at once on `online` and when the tab becomes visible, and uses stateful reconnect. The access token is refreshed before a (re)connect, and a network error during refresh no longer signs the user out. The connection state is shown in the chat header.
   - **Change feed.** Migration `AddMessageChangeFeed`: triggers stamp message inserts, edits, edits of a quoted message, reaction changes, and deletions (tombstones, purged after 30 days) with the transaction id. `GET …/messages/changes?since=` serves them, with the snapshot `xmin` as the cursor.
   - **Catch-up.** Open chats take a cursor before loading and catch up after every reconnect, after their own sends and reactions, and once more when events arrive while a request is in flight. Failed catch-ups retry with backoff. The conversation list and notifications refetch on reconnect. This fixes the stage 2 limitation (deleted messages staying visible).
   - **Hub limits.** Detailed hub errors only in Development; at most 20 connections per user.
   - **Reaction events.** They carry the resulting count, so applying one twice is harmless. Other tabs of the reacting user now update too; before, they ignored that user's own events.
   - **Verification.** The change feed was checked for both chat types (inserts, edits, reactions, deletes, reply detachment, access, `hasMore`). Realtime events were unchanged against the stage 7 capture (reaction events gained `count`), and eviction still works.
   - **Convergence test** (throwaway Node script; readers mirror the frontend logic):
     - Setup: 15 reader tabs (one per writer user included) reach the API through a TCP proxy that resets connections and stalls them for 1–40 s. 3 writers send, reply, edit, delete, and react for 90 s, and the API is killed and restarted mid-test.
     - Result: in three runs (61–99 resets and 43–61 stalls each, about 7,000–9,000 events delivered), every tab's channel and conversation matched a fresh read of the database 3 s after the faults stopped.
     - Short drops were absorbed by stateful reconnect; each run had about 20 full reconnects.
     - Three races the test found are fixed:
       - Replies were not reported when the message they quote was edited.
       - Reaction deltas could be counted twice; events now carry the count.
       - A slow catch-up response could overwrite newer events; that now triggers a follow-up catch-up.

**D. Horizontal scaling — implemented, pending manual verification**

10. Load test a single instance to set concrete targets (connections per instance, delivery latency, catch-up cost) (D15).
11. Redis SignalR backplane and eviction broadcast over it; shared Data Protection keys if required; rate-limit behaviour across instances decided (D12, D14).
12. Several API instances behind Caddy with sticky sessions and active health checks; graceful shutdown and rolling deploys without downtime; database connection budget, adding PgBouncer only if needed; outbox claim-race delay fixed (D13, D14).
13. Repeat the load and fault tests across instances, including killing one instance mid-test.

   Done:
   - **Single-instance baseline** (step 10; Ryzen 7 5700X, the load generator on the same machine):

     | Connections | Rate | Delivered | Delivery p95 | API CPU |
     |---|---|---|---|---|
     | 1,000 | 10 msg/s | 100% | 31 ms | 0.6 cores |
     | 5,000 | 10 msg/s (50k events/s) | 100% | 47 ms | 2.3 cores |
     | 10,000 | 5 msg/s | 100% | 98 ms | 2.6 cores |

     - API killed with 5,000 clients connected: every client recovered, catch-up p95 3 s.
     - The storm exposed two problems, both fixed:
       - `Subscribe` calls stuck pending: hub calls now time out after 15 s and the connection restarts.
       - One instance's database pool used every PostgreSQL connection: the pool size is now capped.
     - Targets: up to about 5,000 connections per instance, delivery p95 under 100 ms, and recovery from an instance loss within about 10 s for most clients.
   - **Scale-out** (steps 11–12):
     - Redis backplane (package 10.0.15), with evictions broadcast over Redis.
     - After a Redis outage, clients are asked to resynchronize.
     - Two API instances in Compose behind Caddy, with cookie affinity and health checks every 2 s.
     - A shutdown drain, so a stopping instance leaves rotation before closing hub connections.
     - A Docker health check, used for rolling deploys with `docker compose up --wait`.
     - Database pool budget: 2 × 40 against `max_connections` 100.
     - The outbox claim uses `SKIP LOCKED`.
     - Data Protection is not used (JWT only). Rate limits and the per-user connection cap stay per instance (documented).
   - **Multi-instance tests** (step 13): the production Compose file run locally, with the load generator inside the Docker network.
     - Cross-instance delivery:
       - 1,000 connections: 100% delivered, p95 46 ms.
       - 5,000 connections: 100% delivered, p95 90 ms. One machine also runs the proxy, Redis and the generator.
       - Connections split about evenly between the instances.
     - Instance loss with 1,000 connected clients and 10 msg/s, all with 0 failed sends:
       - Hard kill: clients recovered within 6.7 s.
       - Graceful stop: 7 s, and clients stayed connected during the 5 s drain. Before the drain, about 10% of moved clients hung for 15–30 s.
       - Rolling restart of both instances: every client recovered, with no failed hub calls.
     - Eviction across instances: PASS in both directions, for space removal and conversation leave.
     - Outbox, two workers on 3,000 rows: each row processed exactly once, both instances took part, no poll stalls.
     - Redis stopped for 10 s: sends kept working and events in the gap were lost. After the restore, every client resynchronized and nothing was missing.
     - Convergence test (resets, stalls, api-1 killed mid-test): converged in 4 of 4 runs.

**E. Host-level high availability (optional, beyond a single VPS) — implemented, failover drill passed**

14. A synchronous PostgreSQL replica on a second host with managed failover (zero loss when a host fails), and replicated object storage (D10).

   Done (optional deployment `deploy/ha`, see [DEPLOYMENT.md](DEPLOYMENT.md), "Multi-host deployment"; the single-host stack stays the default):
   - **Topology.** Three hosts: nodes A and B run the whole stack, and a small witness C runs only etcd and Sentinel. One Compose file serves all three; the role comes from `.env`.
   - **Database.** PostgreSQL 18 under Patroni 4.1.5 with a three-member etcd 3.6.17:
     - Synchronous replication; only the synchronous standby is promoted.
     - The old primary rejoins with `pg_rewind`.
     - pgBackRest archives from whichever node is the primary, and backups follow a failover.
     - The API finds the primary through Npgsql multi-host (`Target Session Attributes=primary`), with no proxy.
   - **Redis.** A master and a replica with three Sentinels; the API connects through the Sentinels.
   - **Entry.** A provider load balancer (TLS, health checks) in front of both nodes. Each node's Caddy balances over all four API instances with a shared cookie secret.
   - **Attachments.** In managed S3 storage (`ObjectStorage:ForcePathStyle` is now configurable).
   - **Change-feed cursors** carry the database timeline (`timeline.xid`). After a failover or a restore, an old cursor makes the client reload the chat once instead of skipping changes in transaction ids the new timeline reuses.
   - **Failover drill** (`deploy/ha/drill/drill.sh`): three simulated hosts on one machine, a client sending through the load balancer the way the web client does.
     - Witness lost: no failover.
     - Primary host killed: a new primary in 24–36 s, and the Redis master followed.
     - The host came back and rejoined as the synchronous standby in 11–17 s.
     - The new primary partitioned from the network: the other node was promoted in 36–38 s, while the isolated node shut its database down at once.
     - Three passing runs (281–501 messages each): 0 acknowledged messages lost, 0 duplicates, the client saw every message, the old cursor made it reload, and WAL archiving worked from the final primary. The longest single send, retrying, waited about 40 s.
     - Fixed during the drill: Npgsql's default 15 s connect timeout made a send stall for 20 s while the lost host was rechecked; the connection string now sets `Timeout=5`.
   - Not covered (revisit if needed):
     - The multi-host restore from backups is documented but not rehearsed.
     - Requests during a failover return `500`, not `503`. The client retries both.
     - Rate limits are per instance, so up to four times the configured limits.

## Current Development Status

Stages 1 (video calls), 2 (messaging), 3 (notifications), and 4 (reliability and performance) are complete. Stage 5 (deployment preparation) and stage 7 (refactoring) are complete.

**Next Steps:** Manually verify search, the refactored flows, the send queue (stage 8 B), reconnect behaviour (stage 8 C: the connection badge, catch-up after going offline, multiple tabs), and the two-instance stack (stage 8 D: chat in two browsers while restarting one API instance); configure off-host backup storage on the server. If the project moves to several hosts: provision the three hosts, private network, load balancer and managed storage, and repeat the failover drill's scenarios there (stage 8 E).