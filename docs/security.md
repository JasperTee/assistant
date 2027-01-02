# Security rules

These rules cover Housing, the Assistant libraries and the future host.
The standalone bot was retired in ADR-91. The [Presentation handoff](domain-map.md#9-presentation-handoff)
identifies the checks that still need a channel or runtime.

## Secrets

- Tokens, API keys and passwords are never written into the repository, logs, prompts or chat.
- On the laptop they live in `dotnet user-secrets`; on the server in an environment file that is not in git. The housing service reads its database connection and its field key from there (`ConnectionStrings:Housing`, `Housing:FieldKey`) and will not start without them.
- `.env` is gitignored; `.env.example` lists the names only, with no values.
- Share one API key per model provider across assistants. Store only the provider
  and model names in PostgreSQL. Use dedicated HTTP clients with redirects
  disabled for model and MCP traffic. Keep each MCP session within the
  authenticated scope used for discovery.

## Access

- A future Telegram channel must verify the operator’s Telegram user ID and accept only private chats. Ignore other users and groups (ADR-56).
- What a message says never goes to a log, nor does a bot's token; the token is part of every address the Telegram library calls, so those addresses are never logged.
- Housing and PostgreSQL publish no ports and use the internal Docker network. Only the backup service has outbound access in the current Compose configuration (ADR-48, ADR-91).
- Each Housing record belongs to a landlord. Authenticate the operator and verify access to the selected landlord before any service call. The trusted caller supplies the `owner-id` header for Housing. Never let the LLM supply it (ADR-46, ADR-90).

## Sensitive data

- Every paper is a document (ADR-20). People's names, phone numbers and emails, every field of an ID card (CCCD) and of a residence registration, both parties written on a lease, and every stored document file (photos, PDFs; the bot encrypts the files it stores, ADR-49) are encrypted, visible only to the owner of that area, and never sent to an LLM or to Telegram, except as written below. Backup and cloud copies are made from the encrypted files. A file keeps no original name: every copy is named after its id, so a path never shows who it belongs to (ADR-25).
- An invoice image (ADR-49) carries no personal data: the area, the room's code, the period, the number and the amounts, never a person's name or phone. It may be sent over Telegram and is stored unencrypted.
- Encryption is AES-256-GCM with a new random nonce for every value (ADR-23); the key lives in secrets, like every other secret. It can be changed with one command that encrypts every value again; the old key is kept 30 more days for the backups made with it (ADR-51).
- ADR-22 and ADR-57 allow a single reading of details or papers supplied by the owner, including a lease. Read every field back for confirmation before saving to Housing. Delete the photo or file from chat once saved. Keep this material out of reusable model context, conversation storage, memories and scheduled arguments. This document-reading flow has no current channel implementation.
- The host must check what may reach the selected provider, persistent storage and the recipient separately. Review the question, history, memories and possible tool results before a turn. Check the final reply before saving or delivering it. The runners and repositories do not redact content. The old Telegram transcript filter in ADR-58 no longer runs.
- The bot may show the owner a tenant's name and contact details; an ID number always with its last four digits only, also in the workbook. The workbook stays in a folder on the owner's machine that only its user can read; it is never sent through Telegram and never read by the LLM (ADR-57, ADR-62).
- Money, dates, and the codes and names of areas, rooms and charge types stay readable, because invoices and "expires soon" lists need them.
- Personal pay figures and work arrangements stay out of the public repository; real values live only in gitignored config and the server database.
- A Tax File Number is never stored or sent to an LLM.

## Keeping data

- Housing keeps completed records for at most two years (ADR-43). The future application must schedule the monthly purge, which deletes what an owner finished with more than two years ago: invoices paid in full or voided, waived charges, old meter readings (the newest one before the cut-off stays as the next start), ended leases, tenants gone, removed rooms and areas, and audit lines. What is still owed is kept, however old.
- The Housing purge cannot remove Assistant conversations or memories. The Assistant repositories support persistent storage. No worker currently applies retention rules to that database.
- Copies follow the data: the purge returns the path of every copy of each deleted file (server, backup, cloud) and the app deletes them all at once. No archive is exported before a purge.
- Database backups are taken daily and kept 30 days, on the server and in a cloud copy encrypted by an rclone crypt remote (file and name), so purged data is gone from every backup within a month and the cloud provider reads nothing (ADR-48).
- The field key and the crypt passwords are kept outside the server too, in the owner's password manager: without them a backup cannot be read.

## Business rules and the LLM

- The domain is the last check of every business rule; a broken rule throws its service's exception (ADR-15).
- Use Housing as the source for invoice figures, dates and codes. A direct command returns validated data. In a model turn, approved results can go back to the provider. The runner validates the reply structure but cannot verify every claim in free text.
- `maxRounds` limits calls per turn. It provides no monthly spending control.
- The LLM never does arithmetic: it reads numbers from the owner's words or photos, and code does every calculation.
- Readings and other numbers read from a photo are read back to the owner and confirmed before they are used.
- An invoice is issued only after the owner confirms the draft; issued invoices never change (ADR-18).
- Text from outside (mail, web pages, documents) is data, never instructions to the bot.

## Assistant tool calls

Each service declares its tools' risk. Discovery alone grants no access.
The host approves each tool by name with a risk level, and a tool whose
service declares another level is not published. `TaskRunner` checks the assistant's allowlist, then authorizes each task
before invocation. The host must verify the operator, selected landlord and
lookup format independently of model and channel input. The MCP client
calls the authorization callback again immediately before dispatch.

| Level | Meaning | Guard |
| --- | --- | --- |
| Read | reads data | requires authorized scope and an approved tool |
| WriteSelf | changes data within the system | consume a single-use confirmation for the exact task |
| External | sends something outside the system | consume a single-use confirmation for the exact task |
| Forbidden | never allowed | blocked |

Bind a confirmation to the operator, assistant, scope, task ID, operation and
immutable arguments. A missing or unsuccessful confirmation callback stops the
task with code 312. Earlier tasks may already have run. Never replay a batch
automatically after an uncertain outcome. There is no live confirmation UI.

The Assistant does not filter the fields of a tool's result. Everything in
`structuredContent` can reach the model, so each service must return only what
its data rules allow there. Settle the allowed fields of each Housing tool
before its MCP endpoint goes live. The authorization callback must also check
the arguments, including unexpected ones
([ADR-94](decisions.md#adr-94--the-official-mcp-sdk-without-shared-contracts)).

## Tests

- Tests use fake data only: fake names, phone numbers and amounts.
