#!/usr/bin/env bash
# Disaster-recovery drill: runs the database, backup and attachment-mirror services against a local
# stand-in for off-host storage, destroys the database and attachment volumes, restores both from
# the off-host copies, and checks that nothing acknowledged before the "disaster" was lost.
# Uses its own compose project (vibebox-drill) and random secrets; production data is never touched.
# Usage: deploy/drill/drill.sh   (needs Docker and openssl)
set -euo pipefail
# Git Bash on Windows would otherwise rewrite "/CN=..." into a file path.
export MSYS_NO_PATHCONV=1

cd "$(dirname "$0")/.."

project=vibebox-drill
work=drill/.work
mkdir -p "$work" drill/certs

if [ ! -f drill/certs/rustfs_cert.pem ]; then
    openssl req -x509 -newkey rsa:2048 -nodes -days 30 -subj "/CN=offsite" \
        -addext "subjectAltName=DNS:offsite" \
        -keyout drill/certs/rustfs_key.pem -out drill/certs/rustfs_cert.pem 2>/dev/null
fi

secret() { openssl rand -hex 16; }
cat > "$work/.env" <<EOF
POSTGRES_DB=vibebox
POSTGRES_USER=vibebox
POSTGRES_PASSWORD=$(secret)
STORAGE_BUCKET=attachments
STORAGE_ACCESS_KEY=$(secret)
STORAGE_SECRET_KEY=$(secret)
BACKUP_S3_ENDPOINT=offsite
BACKUP_S3_REGION=us-east-1
BACKUP_S3_BUCKET=backups
BACKUP_S3_ACCESS_KEY=$(secret)
BACKUP_S3_SECRET_KEY=$(secret)
BACKUP_S3_URI_STYLE=path
BACKUP_S3_PATH_STYLE=true
BACKUP_ENCRYPTION_PASSPHRASE=$(secret)
MIRROR_INTERVAL_SECONDS=10
EOF

compose() {
    docker compose -p "$project" --env-file "$work/.env" \
        -f docker-compose.yml -f drill/docker-compose.drill.yml "$@"
}

sql() { compose exec -T postgres psql -U vibebox -d vibebox -tAc "$1"; }

wait_for_log() {
    local service=$1 pattern=$2
    for _ in $(seq 1 120); do
        compose logs "$service" 2>/dev/null | grep -q "$pattern" && return 0
        sleep 2
    done
    echo "Timed out waiting for '$pattern' in $service." >&2
    compose logs "$service" | tail -30 >&2
    exit 1
}

cleanup() { compose down -v --remove-orphans >/dev/null 2>&1 || true; }
trap cleanup EXIT
cleanup

echo "== Starting database, backups and attachment mirror"
compose up -d --build postgres backup storage-mirror
wait_for_log backup "Backups scheduled"

echo "== Writing data after the full backup"
sql "create table drill (id int primary key, note text not null);"
sql "insert into drill select g, 'acknowledged before the disaster' from generate_series(1, 1000) g;"
expected_rows=$(sql "select count(*) from drill;")

echo "== Uploading an attachment"
compose exec -T storage-mirror sh -c 'echo "attachment body" | rclone rcat source:attachments/drill/file.txt'

# The last commit must reach the archive through archive_timeout alone (no forced switch): this is the RPO.
echo "== Waiting 75 s for archive_timeout and the mirror"
sleep 75
compose exec -T storage-mirror sh -c 'RCLONE_CONFIG_MIRROR_PASSWORD=$(rclone obscure "$BACKUP_ENCRYPTION_PASSPHRASE") rclone ls mirror:current'

echo "== Disaster: destroying the database and attachment volumes"
compose stop >/dev/null 2>&1
compose rm -f >/dev/null 2>&1
docker volume rm "${project}_postgres_data" "${project}_postgres_socket" "${project}_storage_data" >/dev/null

echo "== Restoring the database from the off-host archive"
compose up -d offsite-init
compose run --rm --no-deps --entrypoint sh postgres -c \
    'gosu postgres pgbackrest --stanza=vibebox --type=default restore'
compose up -d postgres
for _ in $(seq 1 60); do
    sql "select 1" >/dev/null 2>&1 && [ "$(sql 'select pg_is_in_recovery()')" = "f" ] && break
    sleep 2
done

restored_rows=$(sql "select count(*) from drill;")

echo "== Restoring attachments from the mirror"
compose up -d storage-init
compose run --rm --no-deps --entrypoint sh storage-mirror -c \
    'RCLONE_CONFIG_MIRROR_PASSWORD=$(rclone obscure "$BACKUP_ENCRYPTION_PASSPHRASE") rclone sync mirror:current source:attachments'
restored_file=$(compose run --rm --no-deps --entrypoint sh storage-mirror -c 'rclone cat source:attachments/drill/file.txt')

echo
echo "Rows: expected $expected_rows, restored $restored_rows"
echo "Attachment: '$restored_file'"

if [ "$restored_rows" = "$expected_rows" ] && [ "$restored_file" = "attachment body" ]; then
    echo "DRILL PASSED"
else
    echo "DRILL FAILED" >&2
    exit 1
fi
