# Scaling and Fault Tolerance — Design Rationale

This document explains the decisions behind stage 8 in [STATUS.md](STATUS.md). STATUS lists the steps and their progress; this file records why each step exists, what was considered instead, and what it costs. Update a decision here when it changes, rather than deleting it.

## Goals

1. **An acknowledged message is never lost.** Once the API has returned `201` for a message or conversation change, it survives a crash of the API, of PostgreSQL, or a lost disk. Losing the whole host may lose at most the last minute (see D9).
2. **A message that was not acknowledged is not lost silently.** The client keeps it, retries it, and shows the user its state. Retries never create duplicates.
3. **Unstable networks degrade gracefully.** Users on flaky mobile or Wi-Fi connections reconnect on their own, without a page reload, and end up with the same state as a user who never disconnected, including edits and deletions they missed.
4. **The API scales horizontally.** Load is handled by adding API instances, with no per-instance state that breaks correctness.

Explicit non-goals for now: multi-region deployment, sharding, microservices, Kafka.

## Failure model

| Failure | Today | After stage 8 |
| --- | --- | --- |
| API process crashes or is redeployed | Saved data is safe; open sockets drop; clients stop retrying after about 42 s | Clients reconnect with backoff and catch up; rolling deploys with two or more instances cause no downtime |
| Network drops for seconds | Events sent meanwhile are lost; a message deleted meanwhile stays visible | Missed changes are fetched on reconnect, deletions included; short drops are replayed by stateful reconnect |
| Network drops for minutes or hours | Reconnect gives up; the user must reload; the access token may expire | Reconnect continues indefinitely with a fresh token, then catches up |
| Send fails with no response (timeout, connection lost after the request left) | The user does not know whether it was saved; a retry can duplicate it | The message stays queued on the client and is retried with the same id, so the server stores it once |
| PostgreSQL crashes | Safe (WAL with `fsync` and `synchronous_commit` on by default) | Unchanged |
| Database disk or host lost | Up to 24 h lost (daily `pg_dump`) | At most the last archived WAL segment, about 1 min (D9); zero with the multi-host deployment (D10), which also fails over in about 25–40 s |
| Attachment storage disk lost | Files since the last manual copy are lost | Bucket mirrored off-host continuously (D11) |
| One API instance of several fails | n/a (single instance) | Load balancer drops it; its clients reconnect to another instance |

## Decisions

### D1. Messages are sent over HTTP; SignalR only notifies

**Decision:** keep sending messages with `POST` and use SignalR only to push changes. Do not move sends to hub methods.

**Why:** an HTTP response is an explicit acknowledgement tied to a committed transaction, with status codes, validation errors, rate limiting, and the upload pipeline already in place. A hub invocation over a socket that dies mid-call leaves the outcome unknown, so a socket-based send would still need the same idempotency (D2), and gains nothing. PostgreSQL is the source of truth; SignalR is a latency optimisation.

### D2. Client-generated message ids make sends idempotent

**Decision:** the client creates a UUID for each message before the first attempt and sends it on every retry. The server stores it as `ClientMessageId`, with a unique index on `(SenderId, ClientMessageId)`. If a retry finds an existing row, the server returns that message with the same response instead of inserting a second one.

**Alternatives:**
- *An `Idempotency-Key` header with a separate key store:* generic, but needs its own table, expiry, and response caching. Storing the id on the message makes the check part of the same insert, with nothing to expire.
- *Making the client id the primary key:* simplest, but lets clients choose primary keys and couples storage to client behaviour. Scoping a separate column by sender avoids collisions between users.

**Client side:** messages waiting to be sent are kept in IndexedDB (via the browser API, no new package), shown as "sending" or "failed — retry", retried when the connection returns, and removed once acknowledged. A message is never removed from the queue on an ambiguous error, only on success or on a definite `4xx` rejection.

Attachments: a retry re-uploads the files. If the first attempt was in fact committed, the server finds the existing message by `ClientMessageId` before storing any objects and discards the new upload, so no orphan objects are left.

**Implementation details:**
- The lookup runs after the membership checks, so a retry cannot return a message from a chat the sender has since lost access to.
- Reusing an id in another chat returns 409.
- Two concurrent retries can both pass the lookup. The unique index rejects the second insert, which `ApplicationDbContext` translates into `DuplicateClientMessageException`; the handler then returns the stored message (and an upload first deletes the objects it stored).
- The retry response includes the message's current reactions, not an empty list.

### D3. Missed events are recovered by catch-up sync, not by guaranteed delivery

**Decision:** realtime events stay best effort, as they are today. After every (re)connect, the client asks the server what changed since the newest state it has, for each open channel or conversation and for the conversation list.

**Alternatives:**
- *Persistent event outbox with per-client acknowledgements, or Kafka:* guarantees delivery, but the server would have to track each client's position across thousands of connections, which is complex and slow. The data that matters is already in PostgreSQL, so asking "what changed since X" is simpler and always correct.
- *Refetching the latest page on reconnect, as today:* misses edits and deletions of older loaded messages, and misses everything when more than one page arrived while the user was away. That is the known limitation recorded in stage 2.

**Consequence:** a lost event costs a short delay, never correctness. This is also why the publishers may swallow push failures (ARCHITECTURE, Realtime).

### D4. Deletions leave tombstones

**Decision:** deleting a message keeps the hard delete (cascades, replies set to `NULL`, and the attachment outbox stay as they are) and also writes a row to `message_tombstones (MessageId, ChannelId | ConversationId, DeletedAtUtc)`. The catch-up endpoint returns the tombstones since the cursor. Tombstones older than a retention period (for example 30 days) are purged; a client offline for longer reloads the chat.

**Alternative:** *soft delete (a `DeletedAtUtc` column on messages):* every message query would need a filter, the content of deleted messages would stay in the database (a privacy problem), and the existing cascade and outbox logic would change. A separate small table keeps today's deletion behaviour intact.

### D5. The change cursor is a PostgreSQL transaction id

**Decision:** every write that catch-up must report (insert, edit, reaction change, tombstone) stores the id of its transaction, `ChangeXid = pg_current_xact_id()` (`xid8`, indexed together with the channel or conversation id). Catch-up for a context reads the `xmin` of the current snapshot, which is the oldest transaction still running. It returns rows with `cursor <= ChangeXid < xmin`, then gives that `xmin` back as the new cursor.

**Why not timestamps or a sequence:** both are assigned when a row is written, not when its transaction commits. A row with a smaller value can become visible after one with a larger value, and a client that has already advanced past it would never see it. With `xmin`, the cursor never moves past a transaction that is still running, so every committed change is returned exactly once. The cost is a delay of milliseconds, the length of the longest open write transaction. `xid8` does not wrap around. This is verified with concurrent writers during implementation.

**Implementation details (D3–D5):**
- Database triggers, not handlers, record changes (migration `AddMessageChangeFeed`), so no code path can forget one. They cover inserts and edits, replies whose quoted message is edited or deleted (`SET NULL`), reaction changes (which touch their message), and deletions, including cascades from a deleted channel or conversation. `ChangeXid` is nullable and unmapped in EF, so adding it did not rewrite the existing messages.
- `GET …/messages/changes?since=` returns the changed messages (full, with reactions), the deleted ids, and the new cursor. Without `since` it returns only the cursor, which a client takes before loading history, so nothing written in between is missed. Above 200 changes it returns `hasMore` instead, and the client reloads the chat.
- Tombstones are purged after 30 days. A client whose cursor is more than 7 days old reloads instead of catching up.
- Clients apply changed messages only inside the loaded window. An old message edited while the client was away is not inserted into the middle of its history.
- A response can be older than events that arrived while it was in flight, such as a slow request on a bad network, and would overwrite them. If any event for the chat arrived during a load or catch-up, the client runs one more catch-up, which returns those changes again. Once events stop, the client is guaranteed to match the database.
- Reaction events carry the resulting count, not only "added/removed", so applying an event twice, or after a catch-up that already included it, leaves the same state.

### D6. One hub connection per browser tab

**Decision:** replace the per-hook `HubConnection` (today up to 3–4 per tab: notifications, conversation list, open chat) with one shared connection. Components subscribe to groups through it, with reference counting; a single `Subscribe(ids[])` hub method replaces the sequential `JoinChannel`/`JoinConversation` calls.

**Why:** fewer sockets per user means proportionally less server memory, fewer keep-alive pings, and a smaller reconnect storm after a restart. Rejoining in one call also shortens the window in which a reconnected client is in no groups.

### D7. Reconnect never gives up, with backoff and jitter

**Decision:** a custom `withAutomaticReconnect` retry policy: exponential backoff with random jitter, capped at about 30 s, retrying indefinitely. When the browser reports `online` or the tab becomes visible, the client reconnects at once. Before each attempt the client refreshes the access token if it is about to expire. Status is shown in the UI: connected, reconnecting, or offline.

**Why jitter:** when an instance restarts, all its clients disconnect at the same moment. Without jitter they all retry at the same instants and overload the instance that is starting up.

### D8. Stateful reconnect for short drops

**Decision:** enable SignalR stateful reconnect (`AllowStatefulReconnects` on the server, `withStatefulReconnect` on the client; available in the `@microsoft/signalr` 10 client we already use). The server buffers messages for a dropped connection for a short time and replays them when the same connection resumes, so a short drop loses nothing and needs no catch-up.

**Why it complements D3 instead of replacing it:** the buffer is bounded and held in memory on one instance. It does not survive a server restart, a long outage, or a move to another instance. Catch-up remains the guarantee; stateful reconnect makes the common short drop cheaper. It needs the client to return to the same instance (D13).

**Implementation details (D6–D8):**
- Client: `features/realtime/messageHubConnection.ts` holds the tab's connection.
  - Starts when a user signs in and stops when they sign out.
  - Subscriptions are reference-counted and sent in batches of up to 500 ids.
  - Every subscription is sent again after each reconnect. Each subscriber's `onReady` then runs, which is when the open chat catches up and the conversation list and notification counter refetch.
  - A failed catch-up is retried with backoff.
- Server:
  - `Subscribe` checks access for every id in one query per kind and returns the rejected ids.
  - The user's own group is joined on connect.
  - A user may hold at most 20 connections; beyond that, the new connection is closed.
  - Keep-alive (15 s) and client timeout (30 s) stay at the SignalR defaults, which satisfy the recommended 1:2 ratio on both sides.
  - Detailed hub errors are enabled only in Development.
- An access token is refreshed before a (re)connect if it expires within a minute. A failed refresh signs the user out only when the server rejects the refresh token, not on a network error.

### D9. Continuous WAL archiving off the host

**Decision:** PostgreSQL archives WAL continuously to object storage on another host or provider with a standard tool (WAL-G or pgBackRest, chosen during implementation; it is an operational tool, not a NuGet or npm package, but still confirmed before adding). `archive_timeout = 60s` bounds the loss for a quiet database. Weekly base backups plus WAL allow point-in-time recovery. The daily `pg_dump` stays as an independent, simple second copy. A restore drill is part of the step: a backup is only proven by restoring it.

**Why first:** this is the largest gap between the goal and today (24 h → about 1 min) and the cheapest step. Nothing else in this plan protects data that is already acknowledged.

**Tool chosen: pgBackRest** (2.58, from the Alpine package repository, baked into a custom `postgres:18-alpine` image). It and WAL-G are the two established tools. pgBackRest was preferred for built-in repository encryption, retention management, asynchronous archiving through a local spool (a slow repository does not stall commits), `check` and `verify` commands, and configuration purely through `PGBACKREST_*` environment variables. A separate `backup` container shares the data volume read-only and the Unix socket, creates the repository on first start, runs `check` so a misconfigured archive fails loudly, and schedules backups with `crond`. Its health check reports the last archiving result from `pg_stat_archiver`.

### D10. Synchronous replica — optional, for RPO = 0 and fast failover

**Decision:** a streaming replica on a second host with synchronous replication makes a commit wait until the standby has the WAL, so losing the primary host loses nothing. Failover needs an orchestrator (Patroni) or a managed PostgreSQL service.

**Cost:** every commit waits one network round trip to the standby, and if the standby is down, commits block unless the configuration falls back to asynchronous replication. It also requires a second host and failover procedures. Adopt it when the project leaves a single VPS, or when "at most one minute" (D9) is not acceptable.

**Implemented as an optional deployment** (`deploy/ha`; the single-host stack stays the default):
- **Database: Patroni with etcd, self-hosted.** It is the established open-source way to run PostgreSQL with automatic failover. A managed PostgreSQL service would be simpler to operate but would teach and demonstrate less.
  - Two database nodes (A, B) and a three-member etcd on A, B and a small witness host C. Two nodes alone cannot tell "the other host died" from "the network between us broke". With a third vote, only the side that keeps a majority may hold the leader key, so there is never a second primary.
  - `synchronous_mode: true` makes Patroni manage `synchronous_standby_names` and promote only the synchronous standby, so a failover loses no acknowledged commit.
  - Not strict: if the standby is down, the primary keeps accepting writes alone. Availability is preferred over blocking every commit while a host is down. No acknowledged write is lost in that window unless the primary's host is lost too.
- **The whole stack on both nodes.** Caddy, two API instances and Redis also run on A and B, so a lost host costs a failover, not an outage until someone moves services by hand.
  - A provider load balancer in front terminates TLS and health-checks both nodes.
  - Redis Sentinel (three sentinels, quorum two) moves the Redis master.
- **Attachments in managed S3 storage.** Replicating self-hosted storage between the nodes would be asynchronous and add another cluster to run. Managed storage is already replicated by the provider, and nothing about attachments is lost with a host.

**Alternatives considered:**
- *HAProxy or PgBouncer in front of the database, routing by Patroni's REST API:* Npgsql already supports several hosts with `Target Session Attributes=primary`, so one less component.
- *`archive_mode=always`, so the standby also archives WAL:* pgBackRest does not support several servers pushing to one repository. Only the primary archives.
- *Kubernetes with an operator (CloudNativePG):* the standard choice at a larger scale, but a whole platform to run for two database nodes.

**Implementation details:**
- **Database image.** It is a second target of `deploy/postgres/Dockerfile`: the pgBackRest image plus Patroni 4.1.5 from PyPI (Alpine does not package it).
- **Bootstrap.** Patroni creates the cluster with data checksums. A post-bootstrap script creates the application role and database, as the official image does on a single host. The application role is not a superuser.
- **Failover timing and limits.**
  - Default timing: `ttl` 30 s, `loop_wait` 10 s.
  - `use_pg_rewind` lets an old primary rejoin as a standby.
  - `max_slot_wal_keep_size` (10 GB) stops a long-absent standby from filling the primary's disk.
  - `max_connections` is 200: four instances × a pool of 40.
- **Backups.**
  - A backup container runs on each node. It takes scheduled backups only while its node is the primary (`run-backup.sh`), so backups follow a failover without reconfiguration.
  - Standbys can replay WAL from the archive (`restore_command`).
  - After an unplanned failover, a full backup is taken by hand. WAL the old primary had not yet pushed is missing from the archive, which limits point-in-time recovery into those minutes, not the data.
- **No watchdog.** A hardware watchdog is not available in containers. Patroni is the container's main process, so if it dies, PostgreSQL stops with it instead of running on as an unsupervised primary.
- **Networking.** Services use host networking bound to the private address, so peers address each other directly and the host firewall applies.
- **Routing.** Both nodes' Caddy list all four API instances with one cookie secret, so the load balancer needs no stickiness.
- **Change-feed cursors across failovers.** A promoted standby starts a new PostgreSQL timeline and may hand out transaction ids that the old primary had already used for transactions that never reached the standby. A client cursor from before the failover could then skip new changes.
  - Cursors therefore carry the timeline (`timeline.xid`, the timeline taken from the current WAL file name, which changes the moment a standby is promoted).
  - A cursor from another timeline, or one ahead of the database (only a restore can produce it), returns `hasMore`, and the client reloads the chat once.
  - Bare transaction ids from older clients reload the same way.

**Measured** with `deploy/ha/drill/drill.sh` (three simulated hosts on one machine, a client sending about 3 messages/s through the load balancer):
- Witness stopped: no failover.
- Primary host killed: a new primary in 24–36 s, and the Redis master moved.
- The killed host rejoined as the synchronous standby 11–17 s after it came back.
- The primary partitioned from the network: the other node was promoted in 36–38 s, while the isolated one shut its database down at once.
- Over two failovers: 0 acknowledged messages lost, 0 duplicates, and the client saw every message.
- The longest a single send waited, retrying, was about 40 s: the failover plus the retry interval.
- In three passing runs, 281–501 messages each.
- The drill found one problem, now fixed: with Npgsql's default 15 s connect timeout, a send stalled for 20 s while the lost host was rechecked. The connection string now sets `Timeout=5`.

### D11. Attachment storage is mirrored off-host

**Decision:** RustFS stays the primary store. The bucket is mirrored to storage on another host or provider. Message rows reference object keys, so a message restored from the database is only complete if its files also exist; the database and file restore procedures are documented together.

**Implementation:** rclone (`rclone/rclone:1`) runs `sync` every 5 minutes through a `crypt` remote, encrypted with the same passphrase as the database backups, into the same off-host bucket. Objects that disappear from the source are moved to `deleted/<date>/` instead of being dropped, and purged after 30 days, so an accidental or malicious deletion can be undone. MinIO's `mc mirror` was not used: MinIO no longer publishes community images on Docker Hub, and rclone works with any S3 provider and adds encryption.

### D12. Redis as the SignalR backplane only

**Decision:** when running more than one API instance, use the Redis backplane (`Microsoft.AspNetCore.SignalR.StackExchangeRedis`). Redis runs in the Compose stack, without persistence, used only for pub/sub.

**Alternatives:**
- *Azure SignalR Service:* managed and scales far, but it is a cloud dependency the project avoids (self-hosted VPS).
- *A custom backplane on PostgreSQL `LISTEN/NOTIFY`:* no new infrastructure, but payloads are limited to 8 KB (`MessageCreated` carries the full message), every instance would share the main database's connections, and we would maintain backplane code ourselves.
- *No backplane, with sticky sessions only:* events reach only the clients on the instance that handled the request, which is incorrect.

**Eviction across instances:** the in-memory `HubConnectionRegistry` stays per instance (it tracks that instance's own connections). An eviction is published as a message on the backplane, and each instance removes its own connections from the groups. No shared connection registry is needed.

This lifts the "Redis — deferred" entry for this one purpose. Redis as a cache is still deferred.

### D13. Sticky sessions at the load balancer

**Decision:** Caddy balances API instances with cookie-based affinity (`lb_policy cookie`) and active health checks on `/health/ready`. A stopping instance drains first: readiness fails and it keeps serving until Caddy has taken it out of rotation (see the implementation details under D15).

**Why:** SignalR negotiation, the long-polling fallback (needed behind some corporate proxies), and stateful reconnect (D8) all require the client to return to the same instance. The alternative, WebSockets-only with `skipNegotiation`, removes the fallback for exactly the users with the worst networks. Affinity matters only to the hub; HTTP requests are stateless either way.

### D14. Remaining per-instance state

- **Rate limiting:** built-in limiters are in memory, so N instances allow up to N times the limit. Accepted and documented: with cookie affinity a browser stays on one instance, so a user's own limit holds there; only clients without the cookie (scripts, the anonymous auth endpoints) can spread over instances. If it matters, limits are divided by the instance count or enforced at Caddy. The per-user hub connection cap (20) is per instance in the same way.
- **Data Protection keys:** checked: nothing uses them. Authentication is JWT bearer only, with no auth cookies or antiforgery, so no shared key ring is needed. This must be revisited if cookies or antiforgery are added.
- **Outbox worker:** the claim is one `UPDATE … WHERE "Id" = (SELECT … FOR UPDATE SKIP LOCKED LIMIT 1) RETURNING *`. Competing workers skip each other's rows instead of racing for the same one, which removes the 5 s claim-race delay.
- **Database connections:** instances × Npgsql pool size must stay below PostgreSQL's `max_connections`. Compose sets `Maximum Pool Size=40` (`API_DB_POOL_SIZE`) for each of the two instances against `max_connections=100`, leaving room for backups and maintenance. The single-instance reconnect storm showed why the cap is needed: with the default pool of 100, one instance used every server slot. PgBouncer is added only if instance count × pool size requires it.

### D15. Measure before and after scaling out

**Decision:** before adding instances, run load and network-fault tests on a single instance with the reliability work done: thousands of connections, a share of clients dropping and reconnecting in a loop, packet loss and latency injected, and an instance restarted mid-test. Record connections per instance, event delivery latency, catch-up cost, and database load. Scale out by the measured limit, not by assumption. The stage 4 measurements (1,000 connections, delivery p95 53 ms) are the baseline. Concrete targets are set at that step and recorded in STATUS.

**Implementation details (D12–D15):**
- **Backplane.** It is enabled when `ConnectionStrings:Redis` is set; without it the API runs as one instance with the in-memory lifetime manager.
  - One `IConnectionMultiplexer` serves the backplane (channel prefix `vibebox`), eviction messages (`vibebox:hub-evictions`), and restore detection.
  - It is created with `AbortOnConnectFail = false`, so the API starts and runs while Redis is down.
  - Package 10.0.15, the patched release for CVE-2026-114147.
- **Evictions.** `HubGroupEvictionBus` publishes each eviction. Every instance, the sender included, removes its own connections from the groups. If publishing fails, the local connections are still evicted, and the others lose the groups when they next reconnect and `Subscribe` checks access.
- **Redis outages.**
  - Redis is not part of readiness: an outage would otherwise take every instance out of rotation at once.
  - Events published during an outage are lost, while hub connections stay open.
  - When the Redis subscription connection is restored, each instance sends `ResyncRequired` to its own connections. The client catches up as after a reconnect: each subscriber's `onReady` runs and lists refetch.
- **Affinity and health.**
  - Caddy uses `lb_policy cookie` and active checks of `/health/ready` every 2 s.
  - A request whose instance cannot be reached is retried on another for up to 10 s, which is why no send failed when an instance was killed.
  - Each API container has a Docker health check on `/health/ready` (curl in the runtime image), so `docker compose up --wait` can gate a rolling deploy.
- **Graceful shutdown (drain).** On SIGTERM, ASP.NET Core fires `ApplicationStopping`, and SignalR closes its connections immediately. Clients reconnected at once, still pinned by their cookie to the stopping instance, which Caddy still considered healthy.
  - What went wrong: in the test, 50–65 of about 500 moved clients hung in `Subscribe` until the 15 s client timeout, and shutdown waited out the full 30 s.
  - The fix: `ShutdownDrain` is an `ApplicationStopping` callback registered after `MapHub`, so it runs before SignalR's (they run in reverse order). It turns readiness unhealthy and keeps the instance serving for `Shutdown:DrainDelaySeconds` (5 s in Compose, longer than Caddy's check interval). Only then are hub connections closed.
  - Result: a stop takes about 7 s, and clients reconnect straight to the other instance.
- **Invocation timeout.** Under overload, a `Subscribe` call could stay pending on a connection that looked healthy: 186 clients in the 5,000-client single-instance storm. The client treats a hub call that has not completed in 15 s as failed and restarts the connection.
- **Test setup.** Scale-out tests run the production Compose file locally: two API instances, Redis and Caddy. The load generator runs inside Caddy's network namespace. Through Docker Desktop's Windows port forwarding, about 15% of reconnecting WebSockets stalled without data under bursts, which the in-network runs showed was not the stack.

### D16. Order of work

Durability first (D9, D11, D2), because only it protects acknowledged data; then unstable-network handling (D3–D8), which is needed at any scale; then horizontal scaling (D12–D14), which brings in new infrastructure and is only worth it once a single instance is shown to be the limit. Host-level high availability (D10) comes last, because it changes the deployment model from one VPS to several hosts.
