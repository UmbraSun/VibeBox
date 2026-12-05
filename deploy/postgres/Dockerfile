# PostgreSQL with pgBackRest for continuous WAL archiving and point-in-time recovery.
# Target "server": the single-host stack. Target "patroni": the multi-host stack (deploy/ha), where
# Patroni runs PostgreSQL and fails over between hosts (SCALING.md, D10).
FROM postgres:18-alpine AS server

RUN apk add --no-cache pgbackrest \
    && install -d -o postgres -g postgres -m 750 /var/spool/pgbackrest /var/lib/pgbackrest

COPY pgbackrest.conf /etc/pgbackrest/pgbackrest.conf
COPY backup-scheduler.sh run-backup.sh /usr/local/bin/
RUN chmod 755 /usr/local/bin/backup-scheduler.sh /usr/local/bin/run-backup.sh

FROM server AS patroni

ARG PATRONI_VERSION=4.1.5

# Alpine does not package Patroni: a pinned release from PyPI in a virtual environment, using
# Alpine's psycopg. curl is for the container health check.
RUN apk add --no-cache python3 py3-psycopg curl \
    && python3 -m venv --system-site-packages /opt/patroni \
    && /opt/patroni/bin/pip install --no-cache-dir "patroni[etcd3]==${PATRONI_VERSION}" \
    && ln -s /opt/patroni/bin/patroni /opt/patroni/bin/patronictl /usr/local/bin/

COPY patroni.yml /etc/patroni/patroni.yml
COPY patroni-post-bootstrap.sh /usr/local/bin/
RUN chmod 755 /usr/local/bin/patroni-post-bootstrap.sh

USER postgres
ENTRYPOINT ["patroni", "/etc/patroni/patroni.yml"]
