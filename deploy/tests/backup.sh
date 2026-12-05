#!/bin/sh
# run in a disposable backup container with an empty /backups volume and a local crypt remote
set -eu

work=$(mktemp -d)
export PGHOST=/tmp PGUSER=postgres BACKUP_DATABASES='housing finance' BACKUP_AT=00:00 BACKUP_REMOTE=encrypted:
export RCLONE_CONFIG="$work/rclone.conf"
touch "$RCLONE_CONFIG"
export RCLONE_CONFIG_ENCRYPTED_TYPE=crypt RCLONE_CONFIG_ENCRYPTED_REMOTE="$work/cloud"
RCLONE_CONFIG_ENCRYPTED_PASSWORD=$(rclone obscure fixture)
export RCLONE_CONFIG_ENCRYPTED_PASSWORD
su postgres -c 'initdb -D /tmp/testpg >/dev/null && pg_ctl -D /tmp/testpg -o "-k /tmp -c listen_addresses=" -l /tmp/testpg.log -w start >/dev/null'
createdb housing
createdb finance
psql -Xq -v ON_ERROR_STOP=1 -d housing -c 'CREATE TABLE sample AS SELECT i, md5(i::text) FROM generate_series(1, 10000) AS i'

day=$(date +%F)
name="housing-$day.dump"
previous="housing-$(psql -XAt -d housing -c 'SELECT CURRENT_DATE - 1').dump"
touch /backups/loose-file
chmod 644 /backups/loose-file
backup.sh now
cp "/backups/$name" "$work/original"

# each database goes to its own folder of the remote
test "$(rclone lsf encrypted:housing)" = "$name"
test "$(rclone lsf encrypted:finance)" = "finance-$day.dump"

# only the owner can read what the backup writes, and earlier files are tightened
test "$(stat -c %a "/backups/$name")" = 600
test "$(stat -c %a /backups/loose-file)" = 600
cp "$work/original" "/backups/$previous"

# a failed replacement of a truncated archive preserves the encrypted copy; a healthy backlog still uploads
size=$(wc -c < "$work/original")
head -c $((size / 2)) "$work/original" > "/backups/$name"
if PGHOST=/missing backup.sh now; then exit 1; fi
test ! -e /backups/.last-run
rclone cat "encrypted:housing/$name" > "$work/download"
cmp "$work/original" "$work/download"
rclone cat "encrypted:housing/$previous" > "$work/download"
cmp "$work/original" "$work/download"

# an unreadable older file is set aside and excluded from transfers: it fails that run only, keeps its cloud copy, and does not
# keep expired cloud copies
head -c $((size / 2)) "$work/original" > "/backups/$previous"
rclone touch --timestamp 2000-01-01T00:00:00 encrypted:housing/housing-2000-01-01.dump
if backup.sh now; then exit 1; fi
test ! -e "/backups/$previous"
test -e "/backups/$previous.damaged"
rclone cat "encrypted:housing/$previous" > "$work/download"
cmp "$work/original" "$work/download"
test -z "$(rclone lsf encrypted:housing --include housing-2000-01-01.dump)"

# the next run is not held back by it, and the set-aside file goes with the old dumps
touch -d '2000-01-01 00:00:00' "/backups/$previous.damaged"
backup.sh now
test "$(cat /backups/.last-run)" = "$day"
test ! -e "/backups/$previous.damaged"
cp "$work/original" "/backups/$previous"

# after today's scheduled work is done, a failed manual upload leaves its new snapshot pending
backup.sh now
test "$(cat /backups/.last-run)" = "$day"
psql -Xq -v ON_ERROR_STOP=1 -d housing -c 'INSERT INTO sample VALUES (10001, md5(random()::text))'
if BACKUP_REMOTE=unconfigured: backup.sh now; then exit 1; fi
test ! -e /backups/.last-run

# the scheduler can finish the upload from disk even while PostgreSQL is unavailable
PGHOST=/missing backup.sh &
scheduler=$!
trap 'kill "$scheduler" 2>/dev/null || true' EXIT
for attempt in $(seq 1 30); do
    [ -s /backups/.last-run ] && break
    sleep 1
done
test "$(cat /backups/.last-run)" = "$day"
rclone cat "encrypted:housing/$name" > "$work/download"
cmp "/backups/$name" "$work/download"
createdb restored
pg_restore --exit-on-error --dbname=restored "$work/download"
test "$(psql -XAt -d restored -c 'SELECT count(*) FROM sample')" = 10001
kill "$scheduler"
wait "$scheduler" || true

# a failed manual dump leaves today's older dump stale: the scheduler dumps again rather than uploading it
psql -Xq -v ON_ERROR_STOP=1 -d housing -c 'INSERT INTO sample VALUES (10002, md5(random()::text))'
if PGHOST=/missing backup.sh now; then exit 1; fi
test -e "/backups/$name.stale"
backup.sh &
scheduler=$!
for attempt in $(seq 1 30); do
    [ -s /backups/.last-run ] && break
    sleep 1
done
test "$(cat /backups/.last-run)" = "$day"
test ! -e "/backups/$name.stale"
rclone cat "encrypted:housing/$name" > "$work/download"
dropdb restored
createdb restored
pg_restore --exit-on-error --dbname=restored "$work/download"
test "$(psql -XAt -d restored -c 'SELECT count(*) FROM sample')" = 10002
echo "backup tests passed"
