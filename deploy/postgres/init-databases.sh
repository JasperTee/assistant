#!/bin/sh
# Runs once, when PostgreSQL starts on an empty data volume (ADR-48): one database and one login per service, each login owning only
# its own database and unable to open the others. For a service added later, run its line by hand (see docs/operations.md).
set -eu

create() {
    psql --no-psqlrc -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname postgres --set=name="$1" --set=password="$2" <<'SQL'
CREATE ROLE :"name" LOGIN PASSWORD :'password';
CREATE DATABASE :"name" OWNER :"name";
REVOKE ALL ON DATABASE :"name" FROM PUBLIC;
SQL
}

create housing "$HOUSING_DB_PASSWORD"
create telegram "$TELEGRAM_DB_PASSWORD"
