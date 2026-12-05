#!/bin/sh
# Runs next to the database container: prepares the pgBackRest repository, makes sure a full
# backup exists, then schedules backups with crond. Job output goes to the container log.
# On a standby (multi-host stack) the repository is prepared by the primary, so only scheduling runs;
# run-backup.sh skips the jobs while the node is a standby.
set -eu

as_postgres() { gosu postgres "$@"; }

until as_postgres pg_isready -q -h /var/run/postgresql; do
    echo "Waiting for PostgreSQL..."
    sleep 2
done

in_recovery=$(as_postgres psql -h /var/run/postgresql -U "$PGBACKREST_PG1_USER" -d "$PGBACKREST_PG1_DATABASE" \
    -tAc "select pg_is_in_recovery()")

if [ "$in_recovery" = f ]; then
    # Idempotent: creates the stanza on first start, verifies it on later starts.
    as_postgres pgbackrest --stanza=vibebox stanza-create

    # Fails unless a WAL segment reaches the repository, so a misconfigured archive is noticed at once.
    as_postgres pgbackrest --stanza=vibebox check

    if ! as_postgres pgbackrest --stanza=vibebox info --output=json | grep -q '"label"'; then
        echo "No backup in the repository yet; taking a full backup."
        as_postgres pgbackrest --stanza=vibebox --type=full backup
    fi
fi

full_schedule="${BACKUP_FULL_SCHEDULE:-30 3 * * 0}"
diff_schedule="${BACKUP_DIFF_SCHEDULE:-30 3 * * 1-6}"

cat > /etc/crontabs/root <<CRON
$full_schedule /usr/local/bin/run-backup.sh full > /proc/1/fd/1 2>&1
$diff_schedule /usr/local/bin/run-backup.sh diff > /proc/1/fd/1 2>&1
CRON

echo "Backups scheduled: full '$full_schedule', differential '$diff_schedule' (UTC)."
exec crond -f -l 8
