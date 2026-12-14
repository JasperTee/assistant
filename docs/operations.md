# Running the assistant on the home server

How the assistant runs on the Ubuntu home server with Docker Compose (ADR-48). Everything is built on the server from this repository;
nothing publishes a port.

```text
compose.yaml (repository root)
├── postgres   one PostgreSQL 18; one database and one login per service or app (housing/housing, telegram/telegram); no published port
├── housing    the housing gRPC service; migrates its database at start; reachable only on the "backend" network
├── telegram   the Telegram app, every bot in one program (ADR-56); migrates its database at start; calls Telegram and the housing service
└── backup     a daily pg_dump of each database, kept 30 days on the server and in an encrypted cloud copy
networks: backend (internal: no way out), outside (the internet, for the Telegram app and the backup)
```

## Once: set up the server

1. Install Docker Engine with the Compose plugin, and clone the repository.
2. Make the folders for the dumps, for rclone's settings and for the workbook, such as `/srv/assistant/backups`,
   `/srv/assistant/rclone` and `/srv/assistant/workbook`. The Telegram app runs as user 1654 in its container and writes the
   workbook there, so give it the workbook folder: `sudo chown 1654 /srv/assistant/workbook`.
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
   - Add a second remote of type `crypt` named `backup`. For Amazon S3, set its storage path to `cloud:assistant-backups/db`,
     using your own bucket name in place of `assistant-backups`. Enable file name encryption and set both crypt passwords.
   - Put `BACKUP_REMOTE=backup:` in `.env`. Each database gets its own folder there, such as `backup:housing/` and later
     `backup:finance/`; in the bucket, these folder names are encrypted too.
   - In that S3 bucket, set a Lifecycle rule with the prefix `db/` and expire current objects after 30 days. This one rule covers
     every database's folder. If versioning is enabled, also expire noncurrent versions after 1 day. S3 applies the rule while the
     server is offline. For another cloud provider, configure expiration on its backup folder where supported.
6. Make the Housing bot in Telegram: send `/newbot` to @BotFather and put the token it gives in `.env` as `TELEGRAM_TOKEN_HOUSING`. Put
   your own Telegram user id, a number that @userinfobot tells you, in `OWNER_TELEGRAM_ID`. The token is a password: whoever has it
   controls the bot. If it leaks, `/revoke` in @BotFather makes a new one.
7. Make a key for Claude's API in the [Claude Console](https://platform.claude.com) and put it in `.env` as `ANTHROPIC_API_KEY`. Set the
   same monthly limit there as in `LLM_MONTHLY_LIMIT` (25 if empty): the app counts what it spends, the console is the second guard.
8. Start everything:

   ```bash
   docker compose up -d --build
   ```

Then send the bot `/status`: it answers that everything is running, and what the LLM has cost this month. The first answer takes a little
longer, while the LLM translates the app's fixed words. Take a backup with `docker compose exec backup backup.sh now`: the one made at
the first start ran before the services had made their tables, so it is empty. A bot runs in one place at a time: stop it on the laptop before it
starts on the server, or Telegram refuses both in turn (error 409 in the log).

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

## The month's bills

On an area's collection day the bot asks for the readings. Send them in chat, such as "P1 1315, P2 1042": the bot saves them at once
and shows each room's invoice, not issued yet, and the rooms still waiting. A wrong number is fixed by sending the right one; a penalty
or a repair is added in words, such as "P2 fine 300000, paid late". Press Issue under the latest list to issue exactly what it shows.
Ask "what is waiting to be issued?" to see the list again (move-in invoices included).

Each invoice issued comes back as a picture to forward to the tenant. The pictures are kept in `invoices` inside `WORKBOOK_DIR`, one
folder per month, such as `invoices/2026-12/2026-12-001.png`. Ask "send me invoice 2026-12-001" (or "the last invoice of P1") to get
one again.

## Payments

Tell the bot "P3 paid 2000000" (or "I gave P1 its deposit back"). It reads back which invoices the money pays, oldest first, and
the balance left on each; press Record. If the money is more than the room owes, the bot asks which charge type to put the rest on
the tab as, such as the rent, and it comes off the room's next invoice. Ask "who owes what?" or "who is late?" for the list.

## The workbook

The Housing bot keeps `housing.xlsx` in `WORKBOOK_DIR`. Send `/workbook` (or ask in your own words): the bot reads the sheets you
edit (your details, areas, charge types, rooms, prices, meters, readings, tenants, leases, residents, ID cards, registrations), lists
what you changed, and saves it all when you press Save. New leases are only recorded while you
enter your existing data. Once it is all in, tell the bot ("I have entered all my data") and press Turn on: from then on a new lease
moves its tenants in on its signing day, with the deposit and a move-in draft. To enter an old lease you forgot, ask the bot to turn
the move-in rule off, save it, then turn the rule on again. Then the bot writes the workbook again from
what the service keeps; while ID details wait for an ID card or a lease, it leaves the workbook as it is. Close the file in Excel first: while it is open, the bot changes nothing.

Next to it the bot keeps `.housing.last.xlsx`, a hidden copy of what it wrote last. It compares the workbook with that copy, so a
change made through the chat meanwhile is not undone. Leave the copy alone; without it, only rows that differ from what the service
keeps are listed, and nothing is removed. Both files are readable by their owner only (user 1654 in the container).

## Update to a new version

After a pull request is merged:

```bash
git pull
```

```bash
docker compose up -d --build
```

The housing service and the Telegram app each apply any new migration when they start.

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

The restored data opens only with the field key it was written with. The `telegram` database is restored the same way, with `telegram` in
place of `housing` in every name, and without the look at the invoices.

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
