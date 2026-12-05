#!/usr/bin/env bash
# Host failover drill for the multi-host stack (deploy/ha). Simulates the three hosts on one Docker
# machine, keeps a client sending messages through the load balancer, and:
#   1. stops the witness host (no failover expected, writes continue);
#   2. kills the host running the PostgreSQL primary (and the Redis master);
#   3. brings it back (it must rejoin as the synchronous standby);
#   4. cuts the new primary's host off the network (it must step down: no split brain);
# then checks that every acknowledged message is stored exactly once, that the client saw all of them,
# and that WAL archiving continues from the new primary.
# Uses its own compose projects (vibebox-ha-*) and random secrets; nothing else is touched.
# Usage: deploy/ha/drill/drill.sh   (needs Docker, openssl, and VibeBox_React/node_modules)
set -euo pipefail
export MSYS_NO_PATHCONV=1

cd "$(dirname "$0")"
work=.work
rm -rf "$work/out"
mkdir -p "$work/certs" "$work/out"
win_path() { (cd "$1" && (pwd -W 2>/dev/null || pwd)); }
drill_dir=$(win_path .)
react_dir=$(win_path ../../../VibeBox_React)

if [ ! -f "$work/certs/rustfs_cert.pem" ]; then
    openssl req -x509 -newkey rsa:2048 -nodes -days 30 -subj "/CN=offsite" \
        -addext "subjectAltName=DNS:offsite" \
        -keyout "$work/certs/rustfs_key.pem" -out "$work/certs/rustfs_cert.pem" 2>/dev/null
fi

secret() { openssl rand -hex 16; }
cat > "$work/common.env" <<EOF
NODE_A_ADDRESS=172.31.250.11
NODE_B_ADDRESS=172.31.250.12
WITNESS_ADDRESS=172.31.250.13
POSTGRES_DB=vibebox
POSTGRES_USER=vibebox
POSTGRES_PASSWORD=$(secret)
PATRONI_SUPERUSER_PASSWORD=$(secret)
PATRONI_REPLICATION_PASSWORD=$(secret)
PATRONI_RESTAPI_PASSWORD=$(secret)
REDIS_PASSWORD=$(secret)
LB_COOKIE_SECRET=$(secret)
JWT_SECRET_KEY=$(secret)$(secret)
STORAGE_ENDPOINT=http://s3:9000
STORAGE_REGION=us-east-1
STORAGE_BUCKET=attachments
STORAGE_ACCESS_KEY=$(secret)
STORAGE_SECRET_KEY=$(secret)
STORAGE_PATH_STYLE=true
LIVEKIT_URL=wss://drill.invalid
LIVEKIT_API_KEY=drill
LIVEKIT_API_SECRET=$(secret)$(secret)
BACKUP_S3_ENDPOINT=offsite
BACKUP_S3_REGION=us-east-1
BACKUP_S3_BUCKET=backups
BACKUP_S3_ACCESS_KEY=$(secret)
BACKUP_S3_SECRET_KEY=$(secret)
BACKUP_S3_URI_STYLE=path
BACKUP_ENCRYPTION_PASSPHRASE=$(secret)
EOF
for host in node-a node-b witness; do
    case $host in
        node-a) address=172.31.250.11 ;;
        node-b) address=172.31.250.12 ;;
        witness) address=172.31.250.13 ;;
    esac
    { cat "$work/common.env"; echo "NODE_NAME=$host"; echo "NODE_ADDRESS=$address"; } > "$work/$host.env"
done

infra() { docker compose -p vibebox-ha-infra --env-file "$work/common.env" -f docker-compose.infra.yml "$@"; }
on() {
    local host=$1; shift
    local profile=()
    [ "$host" != witness ] && profile=(--profile node)
    docker compose -p "vibebox-ha-$host" --env-file "$work/$host.env" "${profile[@]}" \
        -f ../docker-compose.yml -f docker-compose.node.yml "$@"
}
elapsed() { echo "$(( $(date +%s) - $1 )) s"; }
say() { echo "[$(date +%H:%M:%S)] $*"; }

# Patroni's view of the cluster, asked from whichever node answers: "member role state timeline" lines
# (roles with underscores: Leader, Sync_Standby, Replica).
members() {
    local host output
    for host in node-a node-b; do
        output=$(timeout 10 docker exec "vibebox-ha-$host-postgres-1" patronictl -c /etc/patroni/patroni.yml list -f tsv 2>/dev/null \
            | awk -F'\t' 'NR > 1 { role = $4; gsub(/ /, "_", role); print $2, role, $5, $6 }') || true
        if [ -n "$output" ]; then
            echo "$output"
            return 0
        fi
    done
    return 1
}
leader() { members | awk '$2 == "Leader" && $3 == "running" { print $1 }'; }
wait_for() {
    local what=$1 condition=$2 timeout=${3:-180} started
    started=$(date +%s)
    until eval "$condition" >/dev/null 2>&1; do
        if (( $(date +%s) - started > timeout )); then
            say "Timed out waiting for: $what"; members || true; exit 1
        fi
        sleep 1
    done
    say "$what ($(elapsed "$started"))"
}
healthy_pair() { members | awk '$2 == "Leader" && $3 == "running" { l=1 } $2 == "Sync_Standby" && $3 == "streaming" { s=1 } END { exit !(l && s) }'; }
redis_master() {
    docker exec vibebox-ha-witness-sentinel-1 sh -c 'redis-cli -p 26379 -a "$REDIS_PASSWORD" --no-auth-warning sentinel get-master-addr-by-name vibebox | head -1'
}

cleanup() {
    docker rm -f vibebox-ha-writer >/dev/null 2>&1 || true
    for host in node-a node-b witness; do on "$host" down -v --remove-orphans >/dev/null 2>&1 || true; done
    infra down -v --remove-orphans >/dev/null 2>&1 || true
}
[ "${KEEP:-}" = 1 ] || trap cleanup EXIT
cleanup

say "Building images"
on node-a build >/dev/null

say "Starting the network, storage stand-ins and load balancer"
infra up -d --wait s3 offsite lb >/dev/null
infra up buckets --exit-code-from buckets >/dev/null

say "Starting the three hosts"
on witness up -d >/dev/null
on node-a up -d >/dev/null
on node-b up -d >/dev/null
wait_for "Cluster up: leader and synchronous standby" healthy_pair 300
wait_for "API ready through the load balancer" "docker exec vibebox-ha-infra-lb-1 wget -q -T 5 -O /dev/null http://127.0.0.1/health/ready" 300
wait_for "Backups scheduled on the primary" "on $(leader) logs backup | grep -q 'Backups scheduled'" 180
members

say "Starting the client"
docker run -d --name vibebox-ha-writer --network vibebox-ha \
    -v "$drill_dir/writer.mjs:/drill/writer.mjs:ro" \
    -v "$react_dir/node_modules:/drill/node_modules:ro" \
    -v "$drill_dir/.work/out:/out" \
    node:24-alpine node /drill/writer.mjs >/dev/null
wait_for "Client sending" "test -f $work/out/sending" 120
sleep 15

say "== 1. Witness host lost"
on witness kill >/dev/null
sleep 20
initial_leader=$(leader)
say "Leader still $initial_leader"
on witness up -d >/dev/null
sleep 15

say "== 2. Primary host lost (hard kill of $initial_leader)"
other=$([ "$initial_leader" = node-a ] && echo node-b || echo node-a)
say "Redis master before: $(redis_master)"
started=$(date +%s)
on "$initial_leader" kill >/dev/null
wait_for "New leader elected" "[ \"\$(leader)\" = $other ]" 120
say "Failover took $(elapsed "$started")"
wait_for "Redis master moved" "[ \"\$(redis_master)\" != \"\" ] && ! redis_master | grep -q \$(grep NODE_ADDRESS= $work/$initial_leader.env | cut -d= -f2)" 60
say "Redis master after: $(redis_master)"
sleep 20

say "== 3. $initial_leader comes back"
on "$initial_leader" up -d >/dev/null
wait_for "$initial_leader rejoined as synchronous standby" healthy_pair 300
members
sleep 15

say "== 4. Network partition of the primary host ($other)"
started=$(date +%s)
docker network disconnect vibebox-ha "vibebox-ha-$other-machine-1"
wait_for "Leader moved to $initial_leader" "[ \"\$(docker exec vibebox-ha-$initial_leader-postgres-1 patronictl -c /etc/patroni/patroni.yml list -f tsv | awk -F'\t' '\$4 == \"Leader\" { print \$2 }')\" = $initial_leader ]" 120
say "Failover took $(elapsed "$started")"
# No split brain: the isolated node lost its leader key, so it must refuse writes (demoted to a
# read-only standby, or stopped).
write_on() { docker exec "vibebox-ha-$1-postgres-1" psql -h /var/run/postgresql -U postgres -tAc 'select pg_current_xact_id()'; }
wait_for "Isolated $other refuses writes" "! write_on $other" 90
say "Isolated $other: $(docker exec "vibebox-ha-$other-postgres-1" sh -c 'pg_isready -h /var/run/postgresql; psql -h /var/run/postgresql -U postgres -tAc "select case when pg_is_in_recovery() then '"'"'read-only standby'"'"' else '"'"'primary'"'"' end"' 2>&1 | tr '\n' ' ')"
docker network connect --ip "$(grep NODE_ADDRESS= "$work/$other.env" | cut -d= -f2)" vibebox-ha "vibebox-ha-$other-machine-1"
wait_for "$other rejoined as synchronous standby" healthy_pair 300
members
sleep 15

say "Stopping the client"
touch "$work/out/stop"
docker wait vibebox-ha-writer >/dev/null
docker logs vibebox-ha-writer 2>&1 | tail -25

say "== Checks"
final=$(leader)
channel=$(cat "$work/out/channel.txt")
docker exec "vibebox-ha-$final-postgres-1" psql -h /var/run/postgresql -U postgres -d vibebox -tA \
    -c "select \"Id\" || ' ' || coalesce(\"ClientMessageId\"::text, '') from messages where \"ChannelId\" = '$channel'" \
    > "$work/out/stored.txt"
node -e '
const fs = require("fs");
const dir = process.argv[1];
const acked = JSON.parse(fs.readFileSync(dir + "/acked.json"));
const rows = fs.readFileSync(dir + "/stored.txt", "utf8").split(/\r?\n/).filter(Boolean).map((l) => l.split(" "));
const stored = new Set(rows.map((r) => r[0]));
const lost = acked.filter((m) => !stored.has(m.id)).length;
const perClientId = {};
rows.forEach((r) => (perClientId[r[1]] = (perClientId[r[1]] ?? 0) + 1));
const duplicates = Object.values(perClientId).filter((n) => n > 1).length;
const summary = JSON.parse(fs.readFileSync(dir + "/summary.json"));
console.log(`acknowledged ${acked.length}, stored ${rows.length}, lost ${lost}, duplicates ${duplicates}, missing from the client view ${summary.missingFromClientView}`);
console.log(`old-timeline cursor reloads: ${summary.firstCursorNowReloads}; cursors ${summary.firstCursor} -> ${summary.lastCursor}`);
process.exit(lost || duplicates || summary.missingFromClientView || rows.length !== acked.length || !summary.firstCursorNowReloads ? 1 : 0);
' "$work/out"

docker exec "vibebox-ha-$final-backup-1" gosu postgres pgbackrest --stanza=vibebox check >/dev/null
say "WAL archiving works from the current primary ($final)"
say "PASS"
