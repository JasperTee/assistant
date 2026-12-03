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
   - **Let the cloud expire old copies too**, where it can, so retention holds while the server is off: on the backup folder only (the
     crypt remote's root, such as the `assistant-backups/` prefix), expire objects after 31 days. On Amazon S3 that is a Lifecycle rule on
     the prefix; if the bucket keeps versions, the rule must also expire noncurrent versions (after 1 day), or deleted copies stay as old
     versions. Backblaze B2 has lifecycle rules per prefix; Google Drive empties its trash after 30 days. rclone's own clean-up stays as
     well.
6. Start everything:

   ```bash
   docker compose up -d --build
   ```

## Every day

The backup container dumps each database at `BACKUP_AT` (03:00 if empty, in the time zone `TZ`), or at start when that time has
passed and today is not done. A day is done only when every dump and the cloud copy worked; otherwise it tries again every 30
minutes, keeping a good dump of the day so a retry after a network failure only copies. One backup runs at a time. Dumps older than
30 days are deleted on the server and in the cloud, so purged data is gone from every copy within a month (ADR-43). See what it did:

```bash
docker compose logs backup
```

Take a backup now with fresh dumps (before an update, say); it stops at once if another backup is running:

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

Restore into a new database, check it, then swap it in: the database in use is never half restored, and the old one stays until you
drop it. The example restores the dump of 4 December 2026.

1. If the dump is only in the cloud, bring it back first:

   ```bash
   docker compose exec backup rclone copy backup:housing-2026-12-04.dump /backups/
   ```

2. Make an empty database owned by the `housing` login, closed to the other services' logins like the one in use, and restore into
   it in one transaction (an error undoes all of it):

   ```bash
   docker compose exec postgres createdb --username=postgres --owner=housing housing_restore
   ```

   ```bash
   docker compose exec postgres psql --username=postgres --command='REVOKE ALL ON DATABASE housing_restore FROM PUBLIC;'
   ```

   ```bash
   docker compose exec backup pg_restore --single-transaction --exit-on-error --no-owner --role=housing --dbname=housing_restore /backups/housing-2026-12-04.dump
   ```

3. Check it: both databases must show the same access, `{housing=CTc/housing}` and no entry starting with `=` (that one would let every login connect), and the data
   must look right, such as the latest invoices:

   ```bash
   docker compose exec postgres psql --username=postgres --command="SELECT datname, datacl FROM pg_database WHERE datname LIKE 'housing%';"
   ```

   ```bash
   docker compose exec postgres psql --username=housing --dbname=housing_restore --command='SELECT number, status FROM invoices ORDER BY issued_on DESC NULLS LAST LIMIT 5;'
   ```

4. Swap it in: stop the service, keep the old database as `housing_old`, and start again on the restored one:

   ```bash
   docker compose stop housing
   ```

   ```bash
   docker compose exec postgres psql --username=postgres --command='ALTER DATABASE housing RENAME TO housing_old;' --command='ALTER DATABASE housing_restore RENAME TO housing;'
   ```

   ```bash
   docker compose start housing
   ```

5. Once the service works on the restored data, drop the old database:

   ```bash
   docker compose exec postgres dropdb --username=postgres housing_old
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
