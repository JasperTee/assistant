#!/bin/sh
# Daily database backups (ADR-43, ADR-48). Once a day at BACKUP_AT (or at start if that time has passed and today's run is missing),
# each database in BACKUP_DATABASES is dumped to /backups/<database>-<day>.dump. Dumps older than 30 days are deleted here; each
# dump is copied to the rclone remote BACKUP_REMOTE (an encrypting "crypt" remote), where dumps older than 30 days are deleted too.
# "backup.sh now" runs one backup and stops. The connection comes from PGHOST, PGUSER and PGPASSWORD.
set -u

keep_days=30

backup() {
    day=$(date +%F)
    failed=0
    for database in $BACKUP_DATABASES; do
        file="/backups/$database-$day.dump"
        if pg_dump --format=custom --file="$file.part" "$database"; then
            mv "$file.part" "$file"
            echo "$(date '+%F %T') backed up $database to $file"
        else
            rm -f "$file.part"
            echo "$(date '+%F %T') backup of $database FAILED" >&2
            failed=1
        fi
    done

    find /backups -maxdepth 1 -name '*.dump' -mtime +$((keep_days - 1)) -delete

    if [ -z "${BACKUP_REMOTE:-}" ]; then
        echo "$(date '+%F %T') BACKUP_REMOTE is not set: the dumps stay on this server only" >&2
    elif rclone copy /backups "$BACKUP_REMOTE" --include '*.dump' \
        && rclone delete "$BACKUP_REMOTE" --include '*.dump' --min-age "${keep_days}d"; then
        echo "$(date '+%F %T') copied the dumps to $BACKUP_REMOTE"
    else
        echo "$(date '+%F %T') copy to $BACKUP_REMOTE FAILED" >&2
        failed=1
    fi

    echo "$day" > /backups/.last-run
    return $failed
}

if [ "${1:-}" = "now" ]; then
    backup
    exit $?
fi

echo "$(date '+%F %T') backing up $BACKUP_DATABASES every day at $BACKUP_AT"
while true; do
    if expr "$(date +%H:%M)" '>=' "$BACKUP_AT" > /dev/null && [ "$(cat /backups/.last-run 2>/dev/null)" != "$(date +%F)" ]; then
        backup
    fi
    sleep 60
done
