#!/bin/sh
# Daily database backups (ADR-43, ADR-48). Once a day at BACKUP_AT, or at start when that time has passed and today is not done,
# each database in BACKUP_DATABASES is dumped to /backups/<database>-<day>.dump; dumps older than 30 days are deleted here; the dumps
# are copied to the rclone remote BACKUP_REMOTE (an encrypting crypt remote), where dumps older than 30 days are deleted too.
# A dump counts only when the whole archive reads back. A day is marked done only when every dump, the clean-up and the cloud copy
# worked and the mark is written; a failed run is tried again every 30 minutes, keeping a good dump already made that day, so a retry
# after a network failure only copies. One run at a time, scheduled or by hand.
# "backup.sh now" runs once with fresh dumps and stops. The connection comes from PGHOST, PGUSER and PGPASSWORD.
set -u

keep_days=30
retry_seconds=1800
done_file=/backups/.last-run
lock_file=/backups/.lock

log() {
    echo "$(date '+%F %T') $*"
}

# read the whole archive, every table's data included; a cut or damaged file fails (its table of contents alone may still read)
readable() {
    pg_restore --file=/dev/null "$1" 2> /dev/null
}

# dump one database for today, unless reuse is 1 and a wholly readable dump of today is already there
dump() {
    database=$1
    reuse=$2
    file="/backups/$database-$(date +%F).dump"
    if [ "$reuse" = 1 ] && readable "$file"; then
        log "$database: today's dump is already here"
        return 0
    fi

    if pg_dump --format=custom --file="$file.part" "$database" \
        && readable "$file.part" \
        && mv "$file.part" "$file"; then
        log "backed up $database to $file"
    else
        rm -f "$file.part"
        log "backup of $database FAILED" >&2
        return 1
    fi
}

# every dump, the clean-up here, then the cloud copy and its clean-up; today is marked done only if all of it worked and the mark
# is written, and any failure makes the run fail
run() {
    reuse=$1
    failed=0
    for database in $BACKUP_DATABASES; do
        dump "$database" "$reuse" || failed=1
    done

    if ! find /backups -maxdepth 1 -name '*.dump' -mtime +$((keep_days - 1)) -delete; then
        log "deleting the dumps older than $keep_days days FAILED" >&2
        failed=1
    fi

    if [ -z "${BACKUP_REMOTE:-}" ]; then
        log "BACKUP_REMOTE is not set: the dumps stay on this server only" >&2
    elif rclone copy /backups "$BACKUP_REMOTE" --include '*.dump' \
        && rclone delete "$BACKUP_REMOTE" --include '*.dump' --min-age "${keep_days}d"; then
        log "copied the dumps to $BACKUP_REMOTE"
    else
        log "copy to $BACKUP_REMOTE FAILED" >&2
        failed=1
    fi

    if [ "$failed" = 0 ] && ! date +%F > "$done_file"; then
        log "marking today done FAILED" >&2
        failed=1
    fi

    return "$failed"
}

# only one run at a time: a second one, scheduled or by hand, stops at once
locked_run() {
    (
        if ! flock -n 9; then
            log "another backup is running" >&2
            exit 1
        fi

        run "$1"
    ) 9> "$lock_file"
}

if [ "${1:-}" = "now" ]; then
    locked_run 0
    exit $?
fi

log "backing up $BACKUP_DATABASES every day at $BACKUP_AT; a failed run is tried again every $((retry_seconds / 60)) minutes"
while true; do
    if expr "$(date +%H:%M)" '>=' "$BACKUP_AT" > /dev/null && [ "$(cat "$done_file" 2>/dev/null)" != "$(date +%F)" ]; then
        if ! locked_run 1; then
            sleep "$retry_seconds"
            continue
        fi
    fi

    sleep 60
done
