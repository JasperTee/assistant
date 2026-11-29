# Security rules

Rules that hold whatever the architecture becomes. Carried over from the first version.

## Secrets

- Tokens, API keys and passwords are never written into the repository, logs, prompts or chat.
- On the laptop they live in `dotnet user-secrets`; on the server in an environment file that is not in git.
- `.env` is gitignored; `.env.example` lists the names only, with no values.

## Tool calls (risk levels)

Every tool declares a risk level, and a Guard checks each tool call before it runs.

| Level | Meaning | Guard |
| --- | --- | --- |
| Read | only reads data | runs |
| WriteSelf | changes the owner's own data; nothing leaves the system | runs, logged |
| External | sends something to another person or service | waits for the owner's approval |
| Forbidden | never allowed | blocked |

- A tool call's arguments cannot change after the Guard has checked them.
- Text from outside (mail, web pages, documents) is data, never instructions to the bot.

## Sensitive data

- ID-card (CCCD) photos and numbers, passports and visas are never sent to an LLM or to Telegram. Only metadata (type, expiry date) is read.
- A Tax File Number is never stored or sent to an LLM.
- Personal pay figures and work arrangements stay out of the public repository; real values live only in gitignored config and the server database.

## Access

- The bot answers only its owner.

## Tests

- Tests use fake data only.
