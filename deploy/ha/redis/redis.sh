#!/bin/sh
# Redis for the SignalR backplane (pub/sub only, nothing persisted). Node A starts as the master and
# node B as its replica. Sentinel changes the roles on a failover and rewrites this config file, so a
# restarted instance keeps its current role; the file is only written on the first start.
set -eu

conf=/data/redis.conf

if [ ! -f "$conf" ]; then
    cat > "$conf" <<EOF
bind $NODE_ADDRESS 127.0.0.1
port 6379
save ""
appendonly no
requirepass $REDIS_PASSWORD
masterauth $REDIS_PASSWORD
replica-announce-ip $NODE_ADDRESS
EOF
    if [ "$NODE_ADDRESS" != "$NODE_A_ADDRESS" ]; then
        echo "replicaof $NODE_A_ADDRESS 6379" >> "$conf"
    fi
fi

exec redis-server "$conf"
