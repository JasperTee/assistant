#!/bin/sh
# Daily database backups (ADR-43, ADR-48). Once a day at BACKUP_AT, or at start when that time has passed and today is not done,
# each database in BACKUP_DATABASES is dumped to /backups/<database>-<day>.dump; dumps older than 30 days are deleted here; the dumps
# are copied to the rclone remote BACKUP_REMOTE (an encrypting crypt remote), one folder per database (backup:housing/...), where
# dumps older than 30 days are deleted too.
# A dump counts only when the whole archive reads back. A day is marked done only when every dump, the clean-up and the cloud copy
# worked and the mark is written; a failed run is tried again every 30 minutes, keeping a good dump already made that day, so a retry
# after a network failure only copies; a dump whose replacement failed is marked stale and made again. Dumps of earlier days still
# here are copied too, so the cloud catches up after an outage; one that no longer reads back is set aside as .damaged (that run
# fails once) and its cloud copy is kept. The files are readable by their owner only. One run at a time, scheduled or by hand.
# "backup.sh now" runs once with fresh dumps and stops, and clears the day's mark so a failed upload of them is tried again.
# The connection comes from PGHOST, PGUSER and PGPASSWORD. deploy/tests/backup.sh tests all this in CI.
set -u
umask 077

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

# dump one database for today, unless reuse is 1 and a wholly readable, up-to-date dump of today is already there; the file is
# marked stale until a new dump replaces it, so a failed fresh dump is made again rather than its older one reused
dump() {
    database=$1
    file=$2
    if [ "$3" = 1 ] && [ ! -e "$file.stale" ] && readable "$file"; then
        log "$database: today's dump is already here"
        return 0
    fi

    if touch "$file.stale" \
        && pg_dump --format=custom --file="$file.part" "$database" \
        && readable "$file.part" \
        && mv "$file.part" "$file" \
        && rm -f "$file.stale"; then
        log "backed up $database to $file"
    else
        rm -f "$file.part"
        log "backup of $database FAILED" >&2
        return 1
    fi
}

# today's arguments have already passed dump(); also catch up retained dumps from earlier days after an outage. An unreadable
# earlier dump is renamed to .damaged, so it fails this run only and never reaches the cloud; it is deleted with the old dumps.
# Returns 1 when the copy failed, 2 when it worked but an earlier dump was found damaged
copy_dumps() (
    day=$1
    shift
    failed=0
    for archive in /backups/*.dump; do
        [ -f "$archive" ] || continue
        case "$archive" in
            *-"$day".dump) continue ;;
        esac
        if readable "$archive"; then
            set -- "$@" "${archive##*/}"
        else
            if mv "$archive" "$archive.damaged"; then
                log "set aside the unreadable archive $archive as $archive.damaged" >&2
            else
                log "setting aside the unreadable archive $archive FAILED" >&2
            fi
            failed=1
        fi
    done

    # each database into its own folder of the remote, such as backup:housing/housing-2026-12-05.dump
    copied=0
    for database in $(for name in "$@"; do echo "${name%-????-??-??.dump}"; done | sort -u); do
        for name in "$@"; do
            [ "${name%-????-??-??.dump}" != "$database" ] || echo "$name"
        done | rclone copy /backups "$(folder "$database")" --files-from-raw - || copied=1
    done
    [ "$copied" = 0 ] || return 1
    [ "$failed" = 0 ] || return 2
)

# the remote's folder for one database
folder() {
    case "$BACKUP_REMOTE" in
        *: | */) echo "$BACKUP_REMOTE$1" ;;
        *) echo "$BACKUP_REMOTE/$1" ;;
    esac
}

# every dump, the clean-up here, then the cloud copy and its clean-up; today is marked done only if all of it worked and the mark
# is written, and any failure makes the run fail
run() {
    reuse=$1
    day=$(date +%F) || return 1
    if [ "$reuse" = 0 ]; then
        # a manual refresh supersedes any earlier run of the day, even if its upload needs a retry
        rm -f "$done_file" || return 1
    fi
    # tighten files written before the umask
    if ! find /backups -maxdepth 1 -type f -exec chmod go= {} +; then
        log "restricting access to the backups FAILED" >&2
        return 1
    fi
    set --
    failed=0
    for database in $BACKUP_DATABASES; do
        name="$database-$day.dump"
        if dump "$database" "/backups/$name" "$reuse"; then
            set -- "$@" "$name"
        else
            failed=1
        fi
    done

    dumped=$((1 - failed))
    if ! find /backups -maxdepth 1 \( -name '*.dump' -o -name '*.dump.stale' -o -name '*.dump.damaged' \) -mtime +$((keep_days - 1)) -delete; then
        log "deleting the dumps older than $keep_days days FAILED" >&2
        failed=1
    fi

    if [ -z "${BACKUP_REMOTE:-}" ]; then
        log "BACKUP_REMOTE is not set: the dumps stay on this server only" >&2
    else
        copy_dumps "$day" "$@"
        copied=$?
        if [ "$copied" != 0 ]; then
            log "copy to $BACKUP_REMOTE FAILED" >&2
            failed=1
        fi
        # expire old cloud copies only once today's dumps are safely there, so failing uploads never empty the cloud; a damaged
        # earlier dump does not hold this back
        if [ "$dumped" = 1 ] && [ "$copied" != 1 ]; then
            # every database's folder: rclone delete goes into subfolders
            if rclone delete "$BACKUP_REMOTE" --include '*.dump' --min-age "${keep_days}d"; then
                log "copied the verified dumps to $BACKUP_REMOTE"
            else
                log "deleting expired dumps from $BACKUP_REMOTE FAILED" >&2
                failed=1
            fi
        fi
    fi

    if [ "$failed" = 0 ] && ! printf '%s\n' "$day" > "$done_file"; then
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
