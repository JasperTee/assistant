# Running Housing and backups on the home server

Docker Compose runs Housing, PostgreSQL and backups on Ubuntu (ADR-48).
The standalone Telegram app was retired in [ADR-91](decisions.md#adr-91--retire-the-standalone-telegram-app).
The new Assistant has no running host yet. The legacy database and its backups remain in place.

```text
compose.yaml (repository root)
├── postgres   one PostgreSQL 18; one database and one login per service or app (housing/housing, telegram/telegram); no published port
├── housing    the housing gRPC service; migrates its database at start; reachable only on the "backend" network
└── backup     a daily pg_dump of each database, kept 30 days on the server and in an encrypted cloud copy
networks: backend (internal: no way out), outside (outbound access for backups)
```

## Assistant deployment status

The [initial Assistant migration](../src/Assistant.Infrastructure/Database/Migrations)
is tested in disposable PostgreSQL containers. The current Compose stack
provisions and backs up `housing` and `telegram` only. Starting Housing does
not apply Assistant migrations. Keep the legacy `telegram` database intact.

Before a future Assistant rollout, provision a separate database and login
using the [new service procedure](#a-new-service), arrange migration execution,
and verify backup and restore coverage for that database. The host also needs
an authenticated Housing MCP endpoint, scoped access, outbound connectivity
and a secret for each enabled model provider. Housing currently exposes gRPC.
See [ADR-93](decisions.md#adr-93--assistant-storage-and-external-adapters)
for adapter configuration and test limits.

## Once: set up the server

1. Install Docker Engine with the Compose plugin, and clone the repository.
2. Create directories for dumps and rclone settings, for example `/srv/assistant/backups` and `/srv/assistant/rclone`.
3. Copy `.env.example` to `.env` and fill it in. Make the passwords with `openssl rand -hex 24` and the field key with
   `openssl rand -base64 32`; never paste them into chat, a commit or a log.
   Keep `TELEGRAM_DB_PASSWORD` configured. On an empty volume the initializer still creates both databases and logins.
4. **Keep copies outside the server** of the field key (`HOUSING_FIELD_KEY`) and of the rclone crypt passwords, such as in a
   password manager. Without the field key every encrypted field is lost, in the database and in every backup; without the crypt
   passwords the cloud copies cannot be read.
5. Set up the cloud copy with rclone, run inside the backup container so nothing else is installed on the server:

   ```bash
   docker compose run --rm backup rclone config
   ```

   - Add a remote for the cloud (any kind rclone offers: Google Drive, OneDrive, S3, Backblaze B2...), such as `cloud`. A cloud that
     signs in through a browser asks you to run `rclone authorize` on the laptop and paste the result.
   - Add a second remote of type `crypt` named `backup`. For Amazon S3, set its storage path to `cloud:assistant-backups/db`,
     using your own bucket name in place of `assistant-backups`. Enable file name encryption and set both crypt passwords.
   - Put `BACKUP_REMOTE=backup:` in `.env`. Each database gets its own folder there, such as `backup:housing/` and later
     `backup:finance/`; in the bucket, these folder names are encrypted too.
   - In that S3 bucket, set a Lifecycle rule with the prefix `db/` and expire current objects after 30 days. This one rule covers
     every database's folder. If versioning is enabled, also expire noncurrent versions after 1 day. S3 applies the rule while the
     server is offline. For another cloud provider, configure expiration on its backup folder where supported.
6. Start the services.

   ```bash
   docker compose up -d --build
   ```

Check the services with `docker compose ps`. Once Housing has applied its migrations, take a fresh backup with `docker compose exec backup backup.sh now`. The initial backup can predate the migrations.

## Every day

The backup container dumps each database at `BACKUP_AT` (03:00 if empty, in the time zone `TZ`), or at start when that time has
passed and today is not done. It validates each archive before including it in the upload, including earlier days kept locally after
an outage. An earlier archive that no longer reads back is renamed to `.damaged` and left out, and its cloud copy is kept; it fails
that one run only, does not stop the cloud clean-up, and is deleted with the dumps older than 30 days. A failed run is retried after
30 minutes: a dump that worked is reused, so a retry after a failed upload only copies, while a dump that failed is made again (the
older dump of the day is marked stale and never reused). A manual refresh clears the day's completion mark so a failed upload can
retry using the fresh local dump. The cloud clean-up runs only after today's dumps reached the cloud, so failing uploads never empty
it. Backup files are readable by their owner (root) only: use `sudo` to copy one. One backup runs at a time. The script removes dumps
older than 30 days locally and on the configured remote (ADR-43).

```bash
docker compose logs backup
```

Take a backup now with fresh dumps (before an update, say); it stops at once if another backup is running:

```bash
docker compose exec backup backup.sh now
```

## Update to a new version

For an upgrade from a release with the standalone Telegram app, check for a
running bot before updating. Stop it using the previous Compose configuration
when retiring it. Removing the service from the file alone can leave its
container running. Preserve the old workbook directory, database and backups.

After a pull request is merged:

```bash
git pull
```

```bash
docker compose up -d --build
```

Housing applies its migrations at startup. The backup service continues to dump both `housing` and `telegram`.

## Restore a backup

Restore into a new database, check it, then swap it in: the database in use is never half restored, and the old one stays until you
drop it. The example restores the dump of 4 December 2026.

1. If the dump is only in the cloud, bring it back first:

   ```bash
   docker compose exec backup rclone copy backup:housing/housing-2026-12-04.dump /backups/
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

The restored data opens only with the field key it was written with. For the legacy `telegram` database, use the database steps above with the `telegram` login and database names. Verify the restored tables instead of querying Housing invoices. There is no Telegram service to restart in this configuration.

## Change the field key

Change `HOUSING_FIELD_KEY` when it may have leaked (ADR-51). Every encrypted field is written again with the new key in one go;
if anything fails, nothing changes.

1. Make the new key with `openssl rand -base64 32` and keep it in the password manager next to the old one. Keep the old one 30
   more days, until the last backup taken with it is deleted: write that day beside it.
2. Put the new key in `.env` as `HOUSING_NEW_FIELD_KEY`.
3. Stop the service and change the key:

   ```bash
   docker compose stop housing
   docker compose run --rm housing rotate-field-key
   ```

   It prints how many values it encrypted again. An error leaves every value as it was, still under the old key.
4. In `.env`, put the new key in `HOUSING_FIELD_KEY` and empty `HOUSING_NEW_FIELD_KEY`, then start again and take a fresh backup:

   ```bash
   docker compose up -d housing
   docker compose exec backup backup.sh now
   ```

A backup from before the change opens only with the old key: to restore one, start the restored database with that key, then
change it again.

## Look at the data

PostgreSQL publishes no port. Open a session on the server instead; personal fields are encrypted, so SQL shows them as bytes:

```bash
docker compose exec postgres psql --username=housing --dbname=housing
```

## A new service

A new service or app gets its own database and login. Add a `create` line to `deploy/postgres/init-databases.sh` (it runs by itself only on an
empty volume), its password to `.env` and `compose.yaml`, and its database to `BACKUP_DATABASES`; on a server already running, create
them once by hand, reading the password from `.env` so it is never typed (here for a `finance` service):

```bash
docker compose exec -T postgres psql --username=postgres --set=name=finance --set=password="$(grep '^FINANCE_DB_PASSWORD=' .env | cut -d= -f2-)" <<'SQL'
CREATE ROLE :"name" LOGIN PASSWORD :'password';
CREATE DATABASE :"name" OWNER :"name";
REVOKE ALL ON DATABASE :"name" FROM PUBLIC;
SQL
```
