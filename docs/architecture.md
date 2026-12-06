# Architecture

This file describes how KeyHolder is built.
Also read:

- [data flows](data-flows.md) — what happens step by step
- [threat-control matrix](threat-control-matrix.md) — why each safety part exists

## 1. Goals and limits

Each login entry has two locked parts:

- `metadata_envelope`: title, username, email, URL, `d-tags`, `s-tags`, optional `importance`, built-in `icon`, and `icon_color`
- `secret_envelope`: password and notes

Only **title** is required.
All other fields are optional.

### Tags

`d-tags` and `s-tags` are two separate tag lists.
There is no fixed list of tags.
The user can set any string values on each entry.

- **Record type (d-tags):** describe the type of data, for example `Email`, `Account`, `Phone number`.
- **Security category (s-tags):** describe the category or risk of the data, for example `Finance`, `Sensitive`, `Location`.

A tag is one short text (at most 50 characters, no commas or semicolons, no case-insensitive duplicates in one list).
Each tag name can have one display color from a fixed palette. The color is shared by all entries and kept per list (a `Finance` d-tag and a `Finance` s-tag can differ).
A tag exists in the catalog, editor dropdown, and filter list only while at least one entry uses it; unused color rows are pruned on write.
Tag colors are metadata: they belong to the `metadata_envelope` scope and are encrypted with the metadata key.

### Importance

`importance` is an optional number on an entry.
The app uses it when sorting the list before display.

### Icons

Each entry has one built-in icon and one icon color (see [ADR 0012](adr/0012-entry-icons.md)).
Icons are vector paths shipped with the app; users cannot upload images.
Icon colors reuse the tag palette (10 colors including Default).
The list and details show a 40×40 icon; the editor has a picker after the tag editors.

### Version 1 rules

- one person and one vault
- one primary writing device at a time
- complete offline operation
- encrypted SQLite replicas move between hosts **only by hand** (no cloud sync service)
- each hosted app keeps **one durable replica** next to the app (temp file only during export, then replace)
- user approval before an imported replica replaces local data
- important recovery also uses an **independent copy outside the app folder**
- whole-vault replacement, not field-level merging
- **search** using a customizable list of fields (choose 1 to 6 from: title, username, email, URL, `d-tags`, `s-tags`)
- **filter** by `d-tags` and by `s-tags`
- **sort** by name, date, or importance
- optional guarded password-only Auto-Type after Milestone 2

Not in version 1: Cloudflare R2 or any automatic remote storage, auto sync, two writers at once, browser extensions, browser-integrated autofill, sharing, file attachments, a web app, passkeys, remote wipe, or server database queries.

## 2. System overview

```mermaid
flowchart LR
    U[User] -->|master password and actions| A[Windows desktop app]
    A -->|plain text only while unlocked| C[Crypto service]
    C -->|encrypted records| L[(Working SQLite)]
    A -->|export and import by hand| R[(One durable replica)]
```

The working database is the live vault on this device.
The app also keeps **one durable encrypted SQLite replica** next to the app.
During export it may create a temporary file, check it, then replace the durable replica.
You move that durable replica between hosts yourself (for example USB drive or encrypted disk).
There is no cloud upload in version 1.

Trust rules:

1. Clear vault text exists only inside the unlocked app.
2. Working SQLite, replica files, logs, and disks are not trusted for secrets.
3. A copied replica file must not reveal passwords or notes without the master password.
4. If Windows malware controls the unlocked app, it can read secrets.
5. A bad replica file can harm data only if the user replaces the working vault without checks.
   Staged import, temp+replace export, and an independent off-app copy reduce this risk.

## 3. Desktop design

### Domain

Simple C# models and actions like `CreateEntry`, `UpdateEntry`, `SearchEntries`, `FilterEntries`, `SortEntries`, `LockVault`, `ExportReplica`, `ImportReplica`, and `RestoreFromBackup`.
This project does not use WPF, SQLite, or crypto libraries.

### Cryptography

Owns key making, key wrapping, encryption, and secure random numbers.
Other code must not choose nonces, key sizes, or algorithms.

### Infrastructure

Does:

- local SQLite storage and migrations
- working database plus one durable replica
- safe export (temp + replace) and import of encrypted SQLite replicas
- local rollback copies during import
- logging with secrets removed

### Desktop

WPF with MVVM and dependency injection.
The app starts locked.
It asks before an imported replica replaces local data.
It locks after idle time or when Windows locks.

After unlock, the app unlocks metadata so you can search, filter, and sort.
Secret envelopes stay locked.
The password box always shows `••••••••`.
It does not show the real password length.
Reveal and Copy unlock only the selected entry’s secret part for a short time.
The notes have their own Reveal and Copy buttons.
Copy for notes puts only the notes on the clipboard, and it clears after the same timeout as the password.

After Milestone 2, the password row also has **Transmit** next to **Copy**, with the tooltip **“Click in the password input field first, then press this button.”**
Transmit remembers the previous non-KeyHolder foreground top-level window, rejects an inaccessible or higher-integrity target, minimizes KeyHolder, waits 750 milliseconds, verifies that the same top-level window and process regained the foreground at an equal or lower integrity level, and sends only the password as Unicode `SendInput`.
It does not use the clipboard, reveal the password, press Tab or Enter, submit a form, force focus, elevate KeyHolder, or request `uiAccess`.
It cannot verify the exact focused child control or prevent a focus change after the final check.
See [ADR 0014](adr/0014-password-auto-type.md).

#### Window layout

The unlocked view has three panels: tools (change master password, new entry, search, sort, filter), entry list, and details.
The **Change master password** button is the first item in the tools panel, above **+ New entry**; it opens a full-area form (current, new, and confirm password) that replaces the three panels until it is saved or cancelled. While an entry is created or edited, a full-area two-column editor replaces the three panels ([ADR 0011](adr/0011-full-area-two-column-editor.md)).
Each panel has its own scrollbar. The window grows to fit the tools and details panels up to the monitor work area,
and scrollbars appear only after that. It never shrinks by itself.
Scrollbars use the app colors. See [ADR 0010](adr/0010-three-panel-layout-and-adaptive-window.md).

UI polish for this unlocked vault layout is a **completed baseline**. Further UI changes need a justified need and must not break existing views or adjustments without an explicit reason ([ADR 0013](adr/0013-ui-polish-baseline.md)).

#### Search, filter, and sort

- **Search:** the user picks 1 to 6 fields from title, username, email, URL, Record type, and Security category.
  Search looks only in the chosen fields.
- **Filter:** the user can filter the list by `d-tags` and by `s-tags`.
- **Sort:** the user can sort by name (title), date, or importance.

WPF is preferred over WinUI 3 because it is mature, well documented, and enough for a personal Windows app.

## 4. Keys and encrypted records

```text
master password
    │
    └── Argon2id + random salt ──► password key
                                         │
                                         └── unwraps random vault key

random 256-bit vault key
    │
    ├── HKDF-SHA-256("metadata-v1") ──► metadata key
    └── HKDF-SHA-256("secrets-v1") ───► secret key

metadata key + AES-256-GCM ──► metadata envelopes
secret key + AES-256-GCM ───► secret envelopes
```

The master password is never saved or uploaded.
It makes a password key.
That key unlocks the random vault key.
If you change the master password, only the wrapping changes: the app checks the current password, makes a new salt, and wraps the same vault key again in one transaction.
Entry ciphertext does not change.
The master password is the only credential; there is no recovery key, so a forgotten password cannot be recovered.

HKDF keeps keys apart.
Metadata and secrets must not use the same key.
The exact context strings are part of format version 1.
Do not change them without a format upgrade.

Each metadata or secret envelope stores:

- format version
- algorithm name
- new random 96-bit nonce
- ciphertext
- 128-bit auth tag
- checked context: vault ID, entry ID, envelope kind (`metadata` or `secret`), and schema version

Use .NET `RandomNumberGenerator` and `AesGcm`.
Use a maintained Argon2id package.
Store salt, memory, iterations, and parallelism in the vault header.

Example plain text (only to show the model):

```json
{
  "metadata": {
    "title": "Example Mail",
    "username": "alex",
    "email": "alex@example.test",
    "url": "https://mail.example.test",
    "d-tags": ["Email"],
    "s-tags": ["Sensitive"],
    "importance": 3
  },
  "secret": {
    "password": "example-password",
    "notes": "Example private note"
  }
}
```

Each object is saved and encrypted on its own.
Only `metadata.title` must not be empty.
`importance` is optional.
In SQLite you may only see non-secret technical fields, for example:

- random vault and entry IDs
- envelope versions
- deleted flag if trash exists
- ciphertext size
- technical times

Password and notes share one secret envelope.
So Reveal, Copy, or password Transmit must briefly unlock that whole selected secret part.
The UI shows or transmits only the field you asked for: Copy places only that one field on the clipboard, while Transmit sends only the password to the verified foreground top-level target.
It clears temporary data when it can.
It never unlocks secret envelopes for other entries.

## 5. Local SQLite model

The file is `vault.sqlite` (see [ADR 0015](adr/0015-encrypted-vault-format.md) and the [envelope format](envelope-format.md)).
The plain Milestone 1 schema ([ADR 0009](adr/0009-interim-plain-fake-data-schema.md)) is gone; the old `working.sqlite` is deleted at startup.

Tables:

```text
vault
  id, crypto_version, kdf_parameters, salt,
  wrapped_vault_key, fake_data_seeded,
  created_at, updated_at

entry
  id, vault_id, metadata_envelope, secret_envelope,
  metadata_revision, secret_revision,
  created_at, updated_at

vault_blob
  vault_id, kind, envelope, revision     ← tag colors (kind = tag-colors), sealed with the metadata key

replica_state
  vault_id, replica_path,
  last_exported_at,
  local_changed_since_replica
```

All local edits use SQLite transactions.
`local_changed_since_replica` is set in the same transaction as a successful change.
Metadata-only edits replace only `metadata_envelope`.
Password or notes edits replace only `secret_envelope`.
Each replace uses a new nonce and increases that envelope’s revision.

Do not copy the live working SQLite file while it may be changing.
To make a replica, use SQLite backup or an app export to a consistent temporary database, then replace the durable replica safely.

## 6. Replica model (one durable file)

Each hosted app keeps one durable encrypted SQLite replica next to the working vault:

```text
working.sqlite     ← live vault
replica.sqlite     ← one durable replica
replica.tmp.sqlite ← temporary only during export
```

(Exact file names may differ; the roles stay the same.)

### Export

1. Pause writes for a short time.
2. Make a consistent temporary SQLite copy of the working vault.
3. Check that the temporary copy opens and passes basic checks.
4. Replace the durable replica with the temporary file in one safe step.
5. Remove leftover temp files.
6. Clear `local_changed_since_replica` only after a successful export.

Never overwrite the durable replica in place without a checked temp file first.

### Manual move between hosts

1. Copy the durable replica file to the other host by hand.
2. On the other host, import that file with user approval.
3. Import checks the replica, asks for the master password if needed, restores into a temporary database, keeps a rollback, then replaces the working vault.
4. After a good import, export a new durable replica on that host if needed.

Version 1 does not merge two vaults.
The user chooses one full vault.

### Recovery when the durable replica is bad

If the durable replica is damaged, restore from an **independent copy outside the app folder**, or keep using the working vault and export again.
Version 1 does not keep a second long-lived replica beside the app.

## 7. Checking replica state

At application start or before import/export, the app can show simple states:

| State | Meaning | Action |
|---|---|---|
| Clean | Local matches the durable replica | Continue |
| Dirty | Local changed since last export | Offer export |
| Import offered | User selected an external replica file | Ask approval, then staged import |
| No vault | New device | Create vault or import a replica |

Timestamps help display only.
They do not prove which vault should win.

## 8. Import and restore protocol

When the user imports a replica file:

1. Copy the file to a temporary location with size and path limits.
2. Ask for the master password.
3. Open and check the temporary SQLite (schema, consistency, crypto header).
4. Derive keys and authenticate metadata envelopes as needed for checks.
5. Do not unlock every secret envelope during import.
6. Create a rollback copy of the current working database.
7. Close current database connections.
8. Replace the working database in one safe step.
9. Update replica state (and optionally refresh the local durable replica).
10. Unlock metadata for search, filter, and sort.
    Secret envelopes stay ciphertext until a selected secret action.

The app must not replace local data until checks succeed.

## 9. Conflict policy

Version 1 does not merge fields or records from two vaults.

If two hosts both changed data and both have replica files:

- keep both files
- ask the user to choose one full vault or cancel
- never choose only by timestamp
- never silently overwrite working data

Simple rule:

```text
Edit on one device
        ↓
Export durable replica
        ↓
Move the file by hand
        ↓
Import on the other device before editing there
```

## 10. Backup and recovery

The durable replica next to the app is for transfer and quick recovery of the working vault.
For important data, also:

- keep at least one independent encrypted copy **outside** the app folder
- test restore on a clean machine
- keep import rollback copies for a limited time
- explain that losing the master password makes data unreadable forever (there is no recovery key, see [ADR 0015](adr/0015-encrypted-vault-format.md))

Old copies the user kept elsewhere stay unlockable with their original wrapping.
A master-password change does not protect those old files from someone who already has them and the old password.

## 11. External notes

Version 1 has no cloud object API.
Replica files are normal encrypted SQLite databases moved by the user.
Pin and test SQLite backup/export behavior on Windows.
