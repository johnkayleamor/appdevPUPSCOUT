# Runtime smoke checks

`smoke.py` starts the built app over real HTTP and runs the security/runtime
checks. It never opens the source database for writing and never starts the app
against `app.db`.

## Safety

- The source database is opened read-only and copied with SQLite's backup API.
- The app always runs against a temporary database copy.
- The temporary copy gets fresh password hashes from the environment variables,
  so the source accounts and `app.db` are not changed.
- `emails.txt`, logs, and temporary databases stay in the temp directory.
- Account emails, passwords, and the source DB path come from environment
  variables. The script contains no credentials or email addresses.
- The app runs with `ASPNETCORE_ENVIRONMENT=Smoke`, so Development seeding does
  not run.

## Prerequisites

```powershell
dotnet build
```

## Environment variables

Required:

```text
SMOKE_STUDENT_EMAIL       Existing Student account email
SMOKE_STUDENT_PASSWORD    Password for that Student account
SMOKE_ADMIN_EMAIL         Existing Admin account email
SMOKE_ADMIN_PASSWORD      Password for that Admin account
SMOKE_UNKNOWN_EMAIL       Valid email that is NOT in the database
```

Optional:

```text
SMOKE_SOURCE_DB           Source DB path (default: <repo>/app.db)
SMOKE_PORT                Main app port (default: 5099)
SMOKE_SMTP_PORT           SMTP test app port (default: 5100)
SMOKE_KEEP_TEMP           Set to 1 to keep temp DBs and logs
```

Set the values in your shell. Do not put them in this file.

```powershell
$env:SMOKE_STUDENT_EMAIL = '<student-email>'
$env:SMOKE_STUDENT_PASSWORD = '<student-password>'
$env:SMOKE_ADMIN_EMAIL = '<admin-email>'
$env:SMOKE_ADMIN_PASSWORD = '<admin-password>'
$env:SMOKE_UNKNOWN_EMAIL = '<unused-email>'
py -3 tests/smoke/smoke.py
```

## What it checks

- Expired suspension cleanup and expired-lockout policy over HTTP.
- Broken SMTP: 3 connection attempts, one masked error log, normal page response.
- Registration and password reset for known vs unknown emails: status, redirect,
  stable headers, normalized body, and timing.
- Ticket creation rejects equipment from another room, inactive rooms, missing
  IDs, empty/script Other names, Other plus a real ID, and Other names that
  match an existing item; it also ignores posted file fields.
- The old `/Tickets/Photo/{id}` URL returns 404.
- Reporter urgency validates Low/Medium/High, rejects Critical/numeric values and
  invalid High reasons, ignores Low/Medium reasons, and marks High for review.
- Reporters cannot see suggested urgency or the High reason; admins can see both.
- The admin needs-review filter/badge works, and reviewing a ticket clears the
  flag with a `ReviewPriority` audit row even when priority is unchanged.
- Admin availability changes are audited; non-personnel cannot change
  availability; personnel can change their own availability.
- Available personnel receive category-matched automatic assignments; Busy
  personnel do not, and an unassignable ticket is flagged for admin attention.
- The admin needs-assignment filter/badge and assignee availability/load display
  work; Busy assignment requires explicit confirmation and audits the override.
- Invalid role and missing-user role changes are blocked and audited.
- Automatic and manual priority changes are audited.
- The source database hash is unchanged after the run.

## Output

The script prints JSON with one row per check:

```json
{"check": "...", "status": "PASS|FAIL", "evidence": "..."}
```

It exits with code `0` only when every check passes. Set
`SMOKE_KEEP_TEMP=1` to inspect the temporary database and app logs.
