#!/bin/sh
# Takes a pgBackRest backup of the given type (full or diff) if the local server is the primary.
# With Patroni every node runs a backup container; only the current primary's one takes the backup,
# so backups follow a failover without reconfiguration.
set -eu

type=$1

in_recovery=$(gosu postgres psql -h /var/run/postgresql -U "$PGBACKREST_PG1_USER" -d "$PGBACKREST_PG1_DATABASE" \
    -tAc "select pg_is_in_recovery()")

if [ "$in_recovery" = t ]; then
    echo "This node is a standby; the primary takes the $type backup."
    exit 0
fi

exec gosu postgres pgbackrest --stanza=vibebox --type="$type" backup
