# The backup container (ADR-48): pg_dump of the same major version as the server, rclone for the cloud copy, tzdata so BACKUP_AT
# follows the server's time zone.
FROM postgres:18-alpine
RUN apk add --no-cache rclone tzdata
COPY backup.sh /usr/local/bin/backup.sh
RUN chmod +x /usr/local/bin/backup.sh
ENTRYPOINT []
CMD ["/usr/local/bin/backup.sh"]
