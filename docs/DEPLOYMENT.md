# Deployment

VibeBox runs as one Docker Compose stack on a single Linux host. The stack is defined in `deploy/`.

| Service | Image | Role |
|---|---|---|
| `web` | built from `VibeBox_React/Dockerfile` (Caddy) | Serves the React build; proxies `/api`, `/hubs`, `/health` to the API; issues and renews TLS certificates; redirects HTTP to HTTPS |
| `api` | built from `VibeBox/Api/Dockerfile` | ASP.NET Core API and SignalR hub; applies EF Core migrations on startup |
| `postgres` | `postgres:18-alpine` | Database (volume `postgres_data`) |
| `storage` | `rustfs/rustfs` | S3-compatible attachment storage (volume `storage_data`), reachable only inside the stack |
| `storage-init` | `amazon/aws-cli` | Creates the bucket on first start, then exits |

LiveKit is external: a LiveKit Cloud project, or a self-hosted LiveKit server that browsers can reach.

Only Caddy publishes ports (80, 443/tcp, 443/udp). The client and the API share one origin, so production needs no CORS. Additional origins can be allowed through `Cors__AllowedOrigins__0`, `__1`, and so on.

The API keeps state in memory: its SignalR connection registry is per process. Run exactly one `api` replica.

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

```bash
cd /opt/vibebox && git pull
cd deploy && docker compose up -d --build
```

Migrations run when the API starts. Take a backup before updates that include migrations.

## Health checks and monitoring

| Endpoint | Meaning |
|---|---|
| `/health/live` | The API process responds; runs no dependency checks |
| `/health/ready` | PostgreSQL and object storage are reachable; returns 503 `Unhealthy` otherwise |

- Point an external uptime monitor at `https://<domain>/health/ready`.
- Containers restart automatically (`restart: unless-stopped`).
- Logs: `docker compose logs -f api`.
  - API logs are JSON lines with UTC timestamps.
  - Expected 4xx outcomes are not logged as errors, so any `"LogLevel":"Error"` entry needs attention.
  - Docker rotates each container's log at 10 MB × 5 files.

## Rate limiting

Limits use a fixed one-minute window. They are constants in `Api/Extensions/RateLimitingExtensions.cs`.

| Scope | Limit |
|---|---|
| All API requests, per user (per IP when anonymous) | 300 |
| `/api/auth/*`, per IP | 20 |
| Attachment uploads, per user | 30 |

- Health endpoints and the SignalR hub are not limited.
- Rejected requests receive `429` with a `Retry-After` header.

## Backup and recovery

PostgreSQL holds all state except attachment content.

1. **Install the daily backup.** Run `deploy/backup.sh` from cron:

   ```bash
   chmod +x /opt/vibebox/deploy/backup.sh
   # crontab -e
   15 3 * * * /opt/vibebox/deploy/backup.sh >> /var/log/vibebox-backup.log 2>&1
   ```

   The script writes `pg_dump` custom-format files to `deploy/backups/` and keeps them for 14 days (`RETENTION_DAYS`). Copy that folder off the host regularly, for example to another server or a provider's object storage.

2. **Restore a database dump:**

   ```bash
   docker compose stop api
   docker compose exec -T postgres sh -c 'pg_restore -U "$POSTGRES_USER" -d "$POSTGRES_DB" --clean --if-exists' < backups/<file>.dump
   docker compose start api
   ```

3. **Back up attachments.** Attachment objects are in the `vibebox_storage_data` volume. Back it up with a volume or host snapshot, or mirror the bucket with an S3 tool.
   - Restore the database and the storage from points in time that are close together.
   - Messages that reference missing objects return 404 on download.

## Verified locally

The stack was built and run with Docker Desktop, using `DOMAIN=localhost` and Caddy's internal certificate. These all worked through the proxy:

- Registration, login, and token refresh.
- Messaging with realtime delivery over WebSockets, and mention notifications.
- Attachment upload and streamed download, including the access check for non-members, and deletion.
- LiveKit token issuance.
- The auth rate limit (`429`).
- Readiness reporting a storage outage.
- `pg_dump` and `pg_restore --list` on a dump.

Remaining for the target host: a real certificate for the domain, and a video call through LiveKit.

## Notes

- A first start on an empty database logs one EF Core error for the missing `__EFMigrationsHistory` table. This is expected; the migrations then create it.
- MediatR logs a license notice at startup. Check that the MediatR license terms fit how the project is used.
- `rustfs/rustfs:latest` and `amazon/aws-cli:latest` are not pinned. Pin tested versions before relying on the stack long term.
