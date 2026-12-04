#!/bin/sh
# Daily PostgreSQL backup for the compose stack. Run from cron on the host, e.g.:
#   15 3 * * * /opt/vibebox/deploy/backup.sh >> /var/log/vibebox-backup.log 2>&1
# Keeps custom-format dumps in deploy/backups for RETENTION_DAYS days (default 14).
set -eu

cd "$(dirname "$0")"

retention_days="${RETENTION_DAYS:-14}"
backup_dir="backups"
file="$backup_dir/vibebox-$(date -u +%Y%m%dT%H%M%SZ).dump"

mkdir -p "$backup_dir"

# Write to a temporary file first so a failed dump never looks like a valid backup.
docker compose exec -T postgres sh -c 'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Fc' > "$file.partial"
mv "$file.partial" "$file"

find "$backup_dir" -name 'vibebox-*.dump' -mtime +"$retention_days" -exec rm -f {} \;

echo "Backup written: $file"
