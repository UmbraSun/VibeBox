#!/bin/sh
# Redis Sentinel, one on each of the three hosts: two of them must agree that the master is down
# before the replica is promoted. Sentinel rewrites this file as it learns the current master and
# its peers, so it is only written on the first start.
set -eu

conf=/data/sentinel.conf

if [ ! -f "$conf" ]; then
    cat > "$conf" <<EOF
bind $NODE_ADDRESS 127.0.0.1
port 26379
sentinel announce-ip $NODE_ADDRESS
requirepass $REDIS_PASSWORD
sentinel sentinel-pass $REDIS_PASSWORD
sentinel monitor vibebox $NODE_A_ADDRESS 6379 2
sentinel auth-pass vibebox $REDIS_PASSWORD
sentinel down-after-milliseconds vibebox 5000
sentinel failover-timeout vibebox 30000
EOF
fi

exec redis-sentinel "$conf"
