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

Known limitation: in conversations, a message deleted while the client was disconnected remains visible until the chat is reloaded.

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

- The hub connection registry used for eviction is in-memory, valid for a single API instance (a scale-out backplane is deferred together with Redis).
- With several API instances, an outbox worker that loses a claim race waits one poll interval (5 s) even if work remains; failed deletions retry indefinitely with backoff capped at 60 minutes.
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

- **Redis** — unless a measurable need arises for distributed caching or shared state across application instances.
- **Kafka** — unless current event-handling mechanisms prove insufficient.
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

## Current Development Status

Stages 1 (video calls), 2 (messaging), 3 (notifications), and 4 (reliability and performance) are complete. Stage 5 (deployment preparation) and stage 7 (refactoring) are complete.

**Next Steps:** Manually verify search and the refactored flows, then choose the next item from stage 6.