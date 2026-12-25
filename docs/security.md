# Security rules

These rules cover the Housing service and future Assistant integrations. Telegram, file handling and LLM requirements apply when those features are connected. The standalone bot was retired in ADR-91.

## Secrets

- Tokens, API keys and passwords are never written into the repository, logs, prompts or chat.
- On the laptop they live in `dotnet user-secrets`; on the server in an environment file that is not in git. The housing service reads its database connection and its field key from there (`ConnectionStrings:Housing`, `Housing:FieldKey`) and will not start without them.
- `.env` is gitignored; `.env.example` lists the names only, with no values.

## Access

- A future Telegram channel must verify the operator’s Telegram user ID and accept only private chats. Ignore other users and groups (ADR-56).
- What a message says never goes to a log, nor does a bot's token; the token is part of every address the Telegram library calls, so those addresses are never logged.
- Housing and PostgreSQL publish no ports and use the internal Docker network. Only the backup service has outbound access in the current Compose configuration (ADR-48, ADR-91).
- Each Housing record belongs to a landlord. Authenticate the operator and verify access to the selected landlord before any service call. The trusted caller supplies the `owner-id` header for Housing. Never let the LLM supply it (ADR-46, ADR-90).

## Sensitive data

- Every paper is a document (ADR-20). People's names, phone numbers and emails, every field of an ID card (CCCD) and of a residence registration, both parties written on a lease, and every stored document file (photos, PDFs; the bot encrypts the files it stores, ADR-49) are encrypted, visible only to the owner of that area, and never sent to an LLM or to Telegram, except as written below. Backup and cloud copies are made from the encrypted files. A file keeps no original name: every copy is named after its id, so a path never shows who it belongs to (ADR-25).
- An invoice image (ADR-49) carries no personal data: the area, the room's code, the period, the number and the amounts, never a person's name or phone. It may be sent over Telegram and is stored unencrypted.
- Encryption is AES-256-GCM with a new random nonce for every value (ADR-23); the key lives in secrets, like every other secret. It can be changed with one command that encrypts every value again; the old key is kept 30 more days for the backups made with it (ADR-51).
- The exception (ADR-22, ADR-57): the owner may send names, contact details, ID numbers and papers, the lease included, to the bot, as text, photo or file. The LLM gets them for that one reading only, never in later requests (the bot's short memory of the conversation is never stored and leaves out long numbers, ADR-58); every field is read back and confirmed before it is saved; a paper's photo or file is deleted from the chat once saved.
- The bot may show the owner a tenant's name and contact details; an ID number always with its last four digits only, also in the workbook. The workbook stays in a folder on the owner's machine that only its user can read; it is never sent through Telegram and never read by the LLM (ADR-57, ADR-62).
- Money, dates, and the codes and names of areas, rooms and charge types stay readable, because invoices and "expires soon" lists need them.
- Personal pay figures and work arrangements stay out of the public repository; real values live only in gitignored config and the server database.
- A Tax File Number is never stored or sent to an LLM.

## Keeping data

- Everything is kept two years at most (ADR-43). The future application must schedule the monthly purge, which deletes what an owner finished with more than two years ago: invoices paid in full or voided, waived charges, old meter readings (the newest one before the cut-off stays as the next start), ended leases, tenants gone, removed rooms and areas, and audit lines. What is still owed is kept, however old.
- Copies follow the data: the purge returns the path of every copy of each deleted file (server, backup, cloud) and the app deletes them all at once. No archive is exported before a purge.
- Database backups are taken daily and kept 30 days, on the server and in a cloud copy encrypted by an rclone crypt remote (file and name), so purged data is gone from every backup within a month and the cloud provider reads nothing (ADR-48).
- The field key and the crypt passwords are kept outside the server too, in the owner's password manager: without them a backup cannot be read.

## Business rules and the LLM

- The domain is the last check of every business rule; a broken rule throws its service's exception (ADR-15).
- The LLM writes no figure, date or code of its own: it names a command, and the code runs it and writes the answer (ADR-58).
- What the LLM costs is counted and stops at a monthly limit (ADR-58).
- The LLM never does arithmetic: it reads numbers from the owner's words or photos, and code does every calculation.
- Readings and other numbers read from a photo are read back to the owner and confirmed before they are used.
- An invoice is issued only after the owner confirms the draft; issued invoices never change (ADR-18).
- Text from outside (mail, web pages, documents) is data, never instructions to the bot.

## Tool calls in the future Assistant

Each service declares the risk level of its tools. The application must check each call before dispatch.

| Level | Meaning | Guard |
| --- | --- | --- |
| Read | only reads data | runs |
| WriteSelf | changes the owner's own data; nothing leaves the system | waits for the owner's button, one for all the changes of one message (ADR-56); logged |
| External | sends something to another person or service | waits for the owner's approval |
| Forbidden | never allowed | blocked |

A tool call's arguments cannot change after the guard has checked them.

## Tests

- Tests use fake data only: fake names, phone numbers and amounts.
