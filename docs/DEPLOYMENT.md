# Deployment

VibeBox runs as one Docker Compose stack on a single Linux host. The stack is defined in `deploy/`. For high availability across three hosts, see [Multi-host deployment](#multi-host-deployment-high-availability).

| Service | Image | Role |
|---|---|---|
| `web` | built from `VibeBox_React/Dockerfile` (Caddy) | Serves the React build; balances `/api`, `/hubs`, `/health` over the API instances (cookie affinity, health checks); issues and renews TLS certificates; redirects HTTP to HTTPS |
| `api-1`, `api-2` | `vibebox-api`, built from `VibeBox/Api/Dockerfile` | ASP.NET Core API and SignalR hub, two identical instances; apply EF Core migrations on startup |
| `redis` | `redis:8-alpine` | SignalR backplane and hub evictions between the instances (pub/sub only, no persistence) |
| `postgres` | built from `deploy/postgres` (`postgres:18-alpine` + pgBackRest) | Database (volume `postgres_data`); archives every WAL segment off-host |
| `backup` | same image | Creates the pgBackRest repository, checks archiving, and runs scheduled base backups |
| `storage` | `rustfs/rustfs` | S3-compatible attachment storage (volume `storage_data`), reachable only inside the stack |
| `storage-init` | `amazon/aws-cli` | Creates the bucket on first start, then exits |
| `storage-mirror` | `rclone/rclone:1` | Mirrors the attachment bucket, encrypted, off-host every 5 minutes |

LiveKit is external: a LiveKit Cloud project, or a self-hosted LiveKit server that browsers can reach.

Only Caddy publishes ports (80, 443/tcp, 443/udp). The client and the API share one origin, so production needs no CORS. Additional origins can be allowed through `Cors__AllowedOrigins__0`, `__1`, and so on.

The API instances share hub events through Redis; each keeps only its own connections in memory. A browser stays on one instance through Caddy's `vibebox_lb` cookie and moves to another when its instance is down. Background reasoning: [SCALING.md](SCALING.md), D12–D14.

To add an instance:
1. Add `api-3: *api` in `docker-compose.yml` and `api-3:8080` to the upstreams in the `Caddyfile`.
2. Keep instances × `API_DB_POOL_SIZE` (default 40) below PostgreSQL's `max_connections` (100), leaving room for backups.

Instances do not share rate-limit counters or the per-user hub connection cap, so each limit applies per instance.

## Server prerequisites

- Linux host with Docker Engine and the Compose plugin.
- A DNS record for the domain pointing to the host; ports 80 and 443 open.
- The repository checked out on the host, for example in `/opt/vibebox`.

## First deployment

```bash
cd /opt/vibebox/deploy
cp .env.example .env
chmod 600 .env
# Edit .env: set the domain and replace every change-me value.
# Use `openssl rand -hex 32` for passwords and keys.
docker compose up -d --build
docker compose ps
curl https://<domain>/health/ready
```

## Secrets

- All secrets live only in `deploy/.env` on the server; that file is git-ignored.
- Compose passes the secrets to the containers as environment variables, such as `Jwt__SecretKey` and `ObjectStorage__SecretKey`.
- Production does not read `appsettings.Development.json` or user secrets.
- The API refuses to start if `Jwt:SecretKey` is shorter than 32 bytes.
- To rotate a secret, edit `.env` and run `docker compose up -d`.
  - Changing `JWT_SECRET_KEY` signs every user out.
  - RustFS and the API read the storage keys from the same variables, so they change together.

## Updating

Rolling deploy, one API instance at a time, without downtime:

```bash
cd /opt/vibebox && git pull
cd deploy
docker compose build api-1 web              # builds vibebox-api and the client; nothing restarts yet
docker compose up -d --no-deps --wait api-1  # api-1 drains, restarts, and becomes healthy
docker compose up -d --no-deps --wait api-2
docker compose up -d --no-deps web           # only if the client changed
```

- A stopping instance first fails readiness and keeps serving for 5 s (`Shutdown__DrainDelaySeconds`), so Caddy stops routing to it. Then its hub clients reconnect to the other instance and catch up. Requests in flight get up to 30 s to finish.
- Recreating `web` drops every WebSocket once; clients reconnect and catch up. For a `Caddyfile` change alone, reload it instead: `docker compose exec web caddy reload --config /etc/caddy/Caddyfile`.
- Migrations run when the first updated instance starts, while the other still runs the previous version. Keep migrations backward compatible: add columns and tables first, and remove old ones in a later release. Take a backup before updates that include migrations.
- `docker compose up -d --build` also works, but restarts every service at once.

## Health checks and monitoring

| Endpoint | Meaning |
|---|---|
| `/health/live` | The API process responds; runs no dependency checks |
| `/health/ready` | PostgreSQL and object storage are reachable and the instance is not shutting down; returns 503 `Unhealthy` otherwise. Caddy (every 2 s) and the container health check use it |

- Point an external uptime monitor at `https://<domain>/health/ready`.
- Containers restart automatically (`restart: unless-stopped`).
- Logs: `docker compose logs -f api-1 api-2`.
  - API logs are JSON lines with UTC timestamps.
  - Expected 4xx outcomes are not logged as errors, so any `"LogLevel":"Error"` entry needs attention. Exceptions: a stopping instance logs its failing `shutdown` readiness check during the drain, and an outage of Redis logs `Connection to Redis failed` (sends keep working, and clients resynchronize after the restore).
  - Docker rotates each container's log at 10 MB × 5 files.

## Rate limiting

Limits use a fixed one-minute window. They are constants in `Api/Extensions/RateLimitingExtensions.cs`.

Limits are counted per API instance.

| Scope | Limit |
|---|---|
| All API requests, per user (per IP when anonymous) | 300 |
| `/api/auth/*`, per IP | 20 |
| Attachment uploads, per user | 30 |

- Health endpoints and the SignalR hub are not limited.
- Rejected requests receive `429` with a `Retry-After` header.

## Backup and recovery

Everything is copied continuously to **off-host** S3-compatible storage, encrypted with `BACKUP_ENCRYPTION_PASSPHRASE`; the reasoning is in [SCALING.md](SCALING.md) (D9, D11).

| Data | How | Maximum loss if the host is lost |
|---|---|---|
| Database | pgBackRest: WAL archived as each segment completes, at least every 60 s while there are writes (`archive_timeout`); full backup weekly, differential daily; four weeks of point-in-time recovery | About 1 minute |
| Attachments | rclone mirror every `MIRROR_INTERVAL_SECONDS` (300); objects deleted from the bucket are kept under `deleted/<date>/` for 30 days | About 5 minutes |
| Database (second copy) | Optional daily `pg_dump` (`deploy/backup.sh`) | 24 hours |

### Setup

1. Create a bucket at another provider or on another server (never on this host), and a key with access to that bucket only.
2. Fill the `BACKUP_*` variables in `.env` (see `.env.example`). **Store `BACKUP_ENCRYPTION_PASSPHRASE` and the `.env` file outside the server**: without them the backups cannot be read.
3. `docker compose up -d --build`. On first start the `backup` service creates the repository, verifies that a WAL segment reaches it (`pgbackrest check`), and takes the first full backup. Enabling archiving on an existing database restarts PostgreSQL once.

### Monitoring

- `docker compose ps`: `backup` turns **unhealthy** when the latest WAL archiving attempt failed. While archiving fails, PostgreSQL keeps the WAL locally, so nothing is lost yet, but disk usage grows.
- `docker compose exec backup gosu postgres pgbackrest --stanza=vibebox info`: backups and the archived WAL range.
- `docker compose logs backup storage-mirror`: backup and mirror runs.

### Restore the database

Point-in-time recovery into an empty data volume. On a replacement host, check out the repository and put the same `.env` in `deploy/` first.

```bash
cd /opt/vibebox/deploy
docker compose stop api-1 api-2 backup postgres
docker compose rm -f api-1 api-2 backup postgres
docker volume rm vibebox_postgres_data   # skip on a new host
# Latest state:
docker compose run --rm --no-deps --entrypoint sh postgres -c   "gosu postgres pgbackrest --stanza=vibebox restore"
# Or a point in time, e.g. just before an accidental change:
#   "gosu postgres pgbackrest --stanza=vibebox restore --type=time --target='2026-12-05 10:30:00+00' --target-action=promote"
docker compose up -d
```

PostgreSQL replays the archived WAL on start and then accepts connections. The `backup` service continues on the new timeline.

### Restore attachments

```bash
docker compose up -d storage storage-init
docker compose run --rm --no-deps --entrypoint sh storage-mirror -c   'RCLONE_CONFIG_MIRROR_PASSWORD=$(rclone obscure "$BACKUP_ENCRYPTION_PASSPHRASE") rclone copy mirror:current "source:$STORAGE_BUCKET"'
```

A deleted object can be recovered from `mirror:deleted/<yyyymmdd>/` the same way. Restore the database and attachments from close points in time; a message whose object is missing returns 404 on download.

### Restore drill

`deploy/drill/drill.sh` rehearses the whole procedure on the local machine with generated secrets and a local stand-in for the off-host storage (RustFS over TLS):

1. Starts the database, backup, and mirror services.
2. Writes rows after the full backup and uploads an attachment.
3. Waits for `archive_timeout`, without forcing a WAL switch.
4. Destroys the database and attachment volumes.
5. Restores both, and checks that every row and the file came back.

Run it after changing anything in the backup setup. Last result: `DRILL PASSED` (1,000 of 1,000 rows written after the last base backup restored; attachment restored).

### Optional: daily `pg_dump`

An independent, simpler second copy. Run `deploy/backup.sh` from cron (`15 3 * * * /opt/vibebox/deploy/backup.sh >> /var/log/vibebox-backup.log 2>&1`); it keeps dumps in `deploy/backups/` for 14 days (`RETENTION_DAYS`). Restore one with:

```bash
docker compose stop api-1 api-2
docker compose exec -T postgres sh -c 'pg_restore -U "$POSTGRES_USER" -d "$POSTGRES_DB" --clean --if-exists' < backups/<file>.dump
docker compose start api-1 api-2
```

## Multi-host deployment (high availability)

`deploy/ha` runs VibeBox on three hosts, so that losing any one of them loses no acknowledged data and stops the service only for a failover. Reasoning: [SCALING.md](SCALING.md), D10.

| Host | Runs |
|---|---|
| A, B (nodes) | Everything except attachment storage: PostgreSQL under Patroni (one primary, one synchronous standby), its backup scheduler, Redis (master or replica), Redis Sentinel, etcd, `api-1` and `api-2`, and Caddy (`web`) |
| C (witness) | etcd and Redis Sentinel only, so that two of three hosts always decide which node is primary |

- **Attachments and avatars** are stored in managed S3-compatible storage, not on the hosts. The provider replicates them, so the single-host RustFS and rclone mirror are not used.
- **One Compose file for all hosts.** The same `deploy/ha/docker-compose.yml` runs on every host; `deploy/ha/.env` gives the role (`NODE_NAME`, `NODE_ADDRESS`, and `COMPOSE_PROFILES=node` on A and B, empty on C).
- **Networking.** Services use host networking and listen only on the host's private address.
- **Database connections.** The API connects to both database nodes (`Target Session Attributes=primary`), so Npgsql finds the current primary itself.
- **Redis.** The API reaches Redis through the three Sentinels, which name the current master.
- **Routing.** Each node's Caddy balances over all four API instances with the same cookie secret. Whichever node the load balancer picks, a browser stays on the same instance.

### Hosts and network

- **Host sizes.** A and B are sized like the single host; C can be the smallest VPS (1 vCPU, 1 GB). Use three failure domains: different hosts at least, different zones if the provider has them.
- **Private network.** The hosts talk over a private network (the provider's private network or WireGuard). etcd, PostgreSQL replication, Redis and the Patroni API carry no TLS of their own and rely on this.
- **Firewall.** Open these ports only between the three private addresses, and port 80 only to the load balancer. Host networking means the host firewall applies, unlike Docker-published ports.

  | Port | Service | Hosts |
  |---|---|---|
  | 2379, 2380 | etcd | all |
  | 26379 | Sentinel | all |
  | 5432, 8008 | PostgreSQL, Patroni API | A, B |
  | 6379 | Redis | A, B |
  | 8081, 8082 | API instances (Caddy on the other node) | A, B |
  | 80 | Caddy (load balancer) | A, B |

- **Clocks.** Keep them synchronized with NTP.

### Load balancer

A provider-managed load balancer (itself redundant) is the public entry point:
- It terminates TLS for the domain and forwards HTTP to A and B on port 80 over the private network, with `X-Forwarded-For` and `X-Forwarded-Proto`. Caddy trusts these headers from private addresses only.
- Health check: `GET /health/ready`, every 5 s or less.
- WebSockets enabled, with an idle timeout of at least 60 s (the hub sends keep-alives every 15 s).
- No stickiness is needed: affinity is handled by Caddy's cookie.

A floating IP moved between the nodes would also work, but it needs each Caddy to obtain the certificate and is not set up here.

### Storage

- Create the attachment bucket and a key limited to it, and set the `STORAGE_*` values.
- `STORAGE_PATH_STYLE=false` suits most managed services.
- Enable bucket versioning with a lifecycle rule that expires old versions after 30 days. This replaces the single-host mirror's `deleted/` folder for undoing deletions.
- Database backups still go to a separate off-host bucket (`BACKUP_*`), as on a single host.

### First deployment

1. On each host, clone the repository, copy `deploy/ha/.env.example` to `deploy/ha/.env` (`chmod 600`), and fill it in.
   - Everything except the role section is identical on all hosts.
   - Store the passwords in a password manager, together with `BACKUP_ENCRYPTION_PASSPHRASE`.
2. On A and B, build the images: `cd deploy/ha && docker compose build`.
3. Start the three hosts within a few minutes of each other with `docker compose up -d`. A new etcd cluster waits for all three members.
   - The first Patroni node to get the leader key creates the database and the application role.
   - The other node clones it and becomes the synchronous standby.
   - API instances restart until the primary exists, then apply migrations.
4. Check the cluster: `docker compose exec postgres patronictl list` must show a `Leader` and a `Sync Standby` in state `streaming`.
5. Point the domain at the load balancer.

### Operations

All commands run in `deploy/ha` on a node.

**Failures, and what clients notice:**
- **Primary node lost:** writes stop for about 25–40 s (Patroni's `ttl` is 30 s).
  - The standby is promoted and Sentinel moves the Redis master.
  - The load balancer and Caddy route around the lost instances. Clients retry unsent messages with the same id and catch up; open chats reload once, because the database timeline changed (SCALING.md, D10).
  - During the outage, the API logs `500` errors for failed database calls. These are expected.
- **Standby node lost:** the API keeps working.
  - The primary continues without a synchronous standby, which is the trade-off of non-strict synchronous mode, until the standby returns.
  - Clients connected to the lost node's instances reconnect elsewhere.
- **Witness lost:** no effect while A and B are up.
- **Returning node:** it rejoins as the standby by itself, rewinding with `pg_rewind` if needed. If it cannot rejoin, rebuild it from the primary with `docker compose exec postgres patronictl reinit vibebox <node-name>`.
- **Network partition:** a primary cut off from the other two hosts loses its leader key and stops accepting writes before the other node is promoted, so there is never a second primary.

**Planned maintenance of a node:**
1. Move the primary away first: `docker compose exec postgres patronictl switchover --candidate <other-node> --force`. A switchover interrupts writes for a few seconds.
2. Then stop the host or its stack.

**Updates:**
- Use the rolling procedure from [Updating](#updating) on one node, then the other.
- Build on each node; the images are local to each host.

**Settings:** Patroni's PostgreSQL settings live in etcd. Change them with `docker compose exec postgres patronictl edit-config`. `deploy/postgres/patroni.yml` only seeds them for a new cluster.

**Backups:**
- The `backup` container runs on both nodes; only the current primary's takes backups and archives WAL.
- After an unplanned failover, take a full backup on the new primary: `docker compose exec backup /usr/local/bin/run-backup.sh full`. WAL that the old primary had not yet archived is missing from the archive, so point-in-time recovery into the minutes before the failover may not be possible. The data itself is on the new primary.

**Restore** (both database nodes lost; not yet rehearsed, unlike the single-host restore drill):
1. Stop the stack on A and B.
2. On A, restore as in [Restore the database](#restore-the-database), but into the Patroni image:
   ```bash
   docker compose run --rm --no-deps --user postgres --entrypoint sh postgres \
     -c "pgbackrest --stanza=vibebox restore --delta"
   ```
3. Remove the old cluster state from etcd: `docker compose run --rm --no-deps postgres patronictl -c /etc/patroni/patroni.yml remove vibebox`.
4. Start A, which becomes the primary of a new cluster from the restored data. Then start B, which clones it.

### Failover drill

`deploy/ha/drill/drill.sh` runs the whole stack on one Docker machine. Each simulated host is a container whose network namespace its services share, as host networking does. A local Caddy stands in for the load balancer and RustFS for both buckets.

While a client sends messages through the load balancer the way the web client does, the drill:
1. Stops the witness.
2. Kills the primary's host.
3. Brings it back.
4. Cuts the new primary's host off the network.

It then checks:
- Every acknowledged message is stored exactly once.
- The client saw all of them.
- A cursor from before the failovers makes the client reload.
- WAL archiving works from the final primary.

It needs Docker, openssl, and `VibeBox_React/node_modules` (for the SignalR client).

## Verified locally

The stack was built and run with Docker Desktop, using `DOMAIN=localhost` and Caddy's internal certificate. These all worked through the proxy:

- Registration, login, and token refresh.
- Messaging with realtime delivery over WebSockets, and mention notifications.
- Attachment upload and streamed download, including the access check for non-members, and deletion.
- LiveKit token issuance.
- The auth rate limit (`429`).
- Readiness reporting a storage outage.
- `pg_dump` and `pg_restore --list` on a dump.

Scale-out (two API instances, Redis, Caddy) was tested locally with the same Compose file:
- Cross-instance delivery.
- An instance killed, stopped, and both rolling-restarted under load.
- Eviction across instances.
- Two outbox workers.
- A Redis outage.

Results are in [STATUS.md](STATUS.md), stage 8 D.

The multi-host stack passed its failover drill: host loss, a returning host, a network partition, and a lost witness. Results are in [STATUS.md](STATUS.md), stage 8 E.

Remaining for the target host: a real certificate for the domain, and a video call through LiveKit.

## Notes

- A first start on an empty database logs one EF Core error for the missing `__EFMigrationsHistory` table. This is expected; the migrations then create it.
- MediatR logs a license notice at startup. Check that the MediatR license terms fit how the project is used.
- `rustfs/rustfs:latest` and `amazon/aws-cli:latest` are not pinned. Pin tested versions before relying on the stack long term. `rclone/rclone:1` follows the 1.x line; the drill used 1.76.0 and pgBackRest 2.58.0. The multi-host stack pins etcd 3.6.17 and Patroni 4.1.5.
