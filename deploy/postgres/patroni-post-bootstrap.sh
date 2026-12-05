#!/bin/sh
# Runs once, on the node that creates the cluster (Patroni passes a superuser connection string):
# creates the application role and database, as the official image does for POSTGRES_USER/POSTGRES_DB.
set -eu

psql "$1" -v ON_ERROR_STOP=1 \
    -v user="$POSTGRES_USER" -v password="$POSTGRES_PASSWORD" -v db="$POSTGRES_DB" <<'SQL'
CREATE ROLE :"user" LOGIN PASSWORD :'password';
CREATE DATABASE :"db" OWNER :"user";
SQL
