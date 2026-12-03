# Running the assistant on the home server

How the assistant runs on the Ubuntu home server with Docker Compose (ADR-48). Everything is built on the server from this repository;
nothing publishes a port.

```text
compose.yaml (repository root)
├── postgres   one PostgreSQL 18; one database and one login per service (housing/housing); no published port
├── housing    the housing gRPC service; migrates its database at start; reachable only on the "backend" network
└── backup     a daily pg_dump of each database, kept 30 days on the server and in an encrypted cloud copy
networks: backend (internal: no way out), outside (the internet, for the backup only)
```

## Once: set up the server

1. Install Docker Engine with the Compose plugin, and clone the repository.
2. Make the folders for the dumps and for rclone's settings, such as `/srv/assistant/backups` and `/srv/assistant/rclone`.
3. Copy `.env.example` to `.env` and fill it in. Make the passwords with `openssl rand -hex 24` and the field key with
   `openssl rand -base64 32`; never paste them into chat, a commit or a log.
4. **Keep copies outside the server** of the field key (`HOUSING_FIELD_KEY`) and of the rclone crypt passwords, such as in a
   password manager. Without the field key every encrypted field is lost, in the database and in every backup; without the crypt
   passwords the cloud copies cannot be read.
5. Set up the cloud copy with rclone, run inside the backup container so nothing else is installed on the server:

   ```bash
   docker compose run --rm backup rclone config
   ```

   - Add a remote for the cloud (any kind rclone offers: Google Drive, OneDrive, S3, Backblaze B2...), such as `cloud`. A cloud that
     signs in through a browser asks you to run `rclone authorize` on the laptop and paste the result.
   - Add a second remote of type `crypt`, such as `backup`, whose remote is a folder of the first (`cloud:assistant-backups`), with
     file name encryption on and two new passwords. Everything written through it is encrypted, names included.
   - Put `BACKUP_REMOTE=backup:` in `.env`.
6. Start everything:

   ```bash
   docker compose up -d --build
   ```

## Every day

The backup container dumps each database at `BACKUP_AT` (03:00 if empty, in the time zone `TZ`), or at start when that time has
passed and today's dump is missing. Dumps older than 30 days are deleted on the server and in the cloud, so purged data is gone from
every copy within a month (ADR-43). See what it did:

```bash
docker compose logs backup
```

Take a backup now (before an update, say):

```bash
docker compose exec backup backup.sh now
```

## Update to a new version

After a pull request is merged:

```bash
git pull
```

```bash
docker compose up -d --build
```

The housing service applies any new migration when it starts.

## Restore a backup

1. If the dump is only in the cloud, bring it back first:

   ```bash
   docker compose exec backup rclone copy backup:housing-2026-12-04.dump /backups/
   ```

2. Stop the service, restore over its database, and start it again:

   ```bash
   docker compose stop housing
   ```

   ```bash
   docker compose exec backup pg_restore --clean --if-exists --no-owner --role=housing --dbname=housing /backups/housing-2026-12-04.dump
   ```

   ```bash
   docker compose start housing
   ```

The restored data opens only with the field key it was written with.

## Look at the data

PostgreSQL publishes no port. Open a session on the server instead; personal fields are encrypted, so SQL shows them as bytes:

```bash
docker compose exec postgres psql --username=housing --dbname=housing
```

## A new service

A new service gets its own database and login. Add a `create` line to `deploy/postgres/init-databases.sh` (it runs by itself only on an
empty volume), its password to `.env` and `compose.yaml`, and its database to `BACKUP_DATABASES`; on a server already running, create
them once by hand, reading the password from `.env` so it is never typed (here for a `finance` service):

```bash
docker compose exec -T postgres psql --username=postgres --set=name=finance --set=password="$(grep '^FINANCE_DB_PASSWORD=' .env | cut -d= -f2-)" <<'SQL'
CREATE ROLE :"name" LOGIN PASSWORD :'password';
CREATE DATABASE :"name" OWNER :"name";
REVOKE ALL ON DATABASE :"name" FROM PUBLIC;
SQL
```
