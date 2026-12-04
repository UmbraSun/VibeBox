# Architecture VibeBox

## General scheme

The project is divided into backend and frontend.

### Backend

Main projects of the solution:

- `Domain` — entities and business rules.
- `Application` — application scenarios, CQRS/MediatR and interfaces.
- `Infrastructure` — EF Core, PostgreSQL, repositories and external integrations.
- `Api` — HTTP API, authentication, SignalR and application configuration.

Dependency direction: `Api` and `Infrastructure` use `Application`; `Application` uses `Domain`. `Domain` does not depend on external layers.

Conventions:

- Controllers only map HTTP requests (records in `Api/Contracts`) to MediatR commands/queries and return their results; handlers return response models.
- Repositories add, remove, and query; the handler commits through `IApplicationDbContext.SaveChangesAsync` (one unit of work per command). The only exception is creating a direct conversation, which saves to detect a concurrent duplicate through the unique constraint.
- Space and channel membership checks go through `SpaceAccessGuard` (404 → 409 wrong channel type → 403).

### Frontend

React + TypeScript + Vite. The source code is located in `VibeBox_React/src`, an alias is used `@` for import from `src`.

Key interface areas: authorization, workspaces/channels, messages, and individual or group conversations.

## Key technical solutions

- PostgreSQL — primary persistent data storage.
- EF Core — access to data and schema migrations.
- CQRS/MediatR — organization of application scenarios.
- JWT access/refresh — authorization.
- SignalR — delivery of message events and updates in real-time.
- LiveKit — video call infrastructure.
- S3-compatible storage — storage of attachment content; metadata and object keys are stored in PostgreSQL.

## Messages and Attachments

A message belongs to exactly one context: a channel or a conversation. Replies and reactions are supported.

Attachments are stored separately from PostgreSQL. Access to downloads is checked on the backend considering the user's membership in the corresponding workspace or conversation. Files are served as streams, without preloading the entire content into memory.

User avatars use the same storage. They are served without authentication from `/api/avatars/{avatarId}`: the id is random and changes on every upload, so responses can be cached indefinitely.

Deletion of objects from the storage is performed through the Outbox. Worker picks up available tasks with a time-limited lock. `LockId` protects the record from being changed by an outdated handler after a subsequent task capture.

## Search

`ISearchRepository` (Infrastructure) searches only what the user can access: their spaces and those spaces' channels, and their conversations. Message search uses PostgreSQL full text: a GIN expression index on `to_tsvector('simple', "Content")`, and a prefix tsquery built from the letters and digits of each search word, so user input never reaches tsquery syntax. Results are ordered newest first and paged with a message cursor.

## Realtime

SignalR is used for notifications about new/edited/deleted messages, reactions, and conversation updates. The persistent state of messages is stored in PostgreSQL; SignalR is not a history storage.

Command handlers publish these events after saving through `IRealtimeEventPublisher` (Application), implemented in `Api` with the hub context. Delivery is best effort: a failed push is logged and does not fail the request, since clients reload state on reconnect.

`MessageCreated` carries the full message, mapped once on the server, so viewers add it without refetching history. When a member is removed from a space or a conversation (or leaves it), their connections are removed from the affected channel/conversation groups at once, using an in-memory registry of each user's hub connections; this assumes a single API instance.

## Notifications

User notifications (mentions, replies, membership additions) are created by the Application command handlers in the same transaction as the action that triggers them. After saving, `IUserNotificationPublisher` (implemented in `Api` with SignalR) sends `NotificationsChanged` to the recipients' user groups; clients then refetch the list and unread count over HTTP. Notifications are only returned while the user still has access to their space or conversation.

## Deployment

Production is a single-host Docker Compose stack (`deploy/`): Caddy serves the client and reverse-proxies the API on the same origin with automatic HTTPS; PostgreSQL and S3-compatible storage (RustFS) run in the stack; LiveKit is external. The API runs as a single instance (the SignalR connection registry is in memory), exposes `/health/live` and `/health/ready`, applies built-in rate limiting, and writes JSON logs. Details: [DEPLOYMENT.md](DEPLOYMENT.md).
