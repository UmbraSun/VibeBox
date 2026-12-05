#!/bin/sh
# Mirrors the attachments bucket to encrypted off-host storage every MIRROR_INTERVAL_SECONDS.
# Objects deleted from the source are moved to deleted/<date>/ in the mirror and purged after
# MIRROR_DELETED_RETENTION_DAYS, so an accidental deletion can still be recovered.
set -eu

: "${RCLONE_CONFIG_OFFSITE_ENDPOINT:=https://$BACKUP_S3_ENDPOINT}"
export RCLONE_CONFIG_OFFSITE_ENDPOINT

# rclone expects the crypt password in its obscured form.
RCLONE_CONFIG_MIRROR_PASSWORD="$(rclone obscure "$BACKUP_ENCRYPTION_PASSPHRASE")"
export RCLONE_CONFIG_MIRROR_PASSWORD

interval="${MIRROR_INTERVAL_SECONDS:-300}"
retention_days="${MIRROR_DELETED_RETENTION_DAYS:-30}"

while true; do
    if rclone sync "source:$STORAGE_BUCKET" mirror:current \
        --backup-dir "mirror:deleted/$(date -u +%Y%m%d)" \
        --transfers 4 --stats-one-line --stats-log-level NOTICE; then
        echo "Mirror up to date at $(date -u +%Y-%m-%dT%H:%M:%SZ)."
        rclone delete mirror:deleted --min-age "${retention_days}d" --rmdirs --log-level ERROR || true
    else
        echo "Mirror run failed; retrying in ${interval}s." >&2
    fi

    sleep "$interval"
done
