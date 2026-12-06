# ADR 0015 — Encrypted vault format, fresh start, and no recovery key

- **Status:** Accepted
- **Date:** 2026-12-06
- **Milestone:** 2
- **Supersedes:** [ADR 0009](0009-interim-plain-fake-data-schema.md)

## Context

Milestone 1 stored fake demo data in plain columns.
Milestone 2 must put every entry into a metadata envelope and a secret envelope ([ADR 0002](0002-per-entry-encryption.md)), protect the vault key with the master password, and keep search, filter, and sort on unlocked metadata only.

## Decision

1. **Format.** The format is specified in the [envelope format](../envelope-format.md): Argon2id password key, random 256-bit vault key, HKDF-SHA-256 with `metadata-v1` and `secrets-v1`, AES-256-GCM, a new random nonce for every seal, and checked vault id, entry id, kind, and schema version.
2. **Fresh start.** The encrypted vault is a new file, `vault.sqlite`, with a new schema that starts at migration version 1. The old plaintext `working.sqlite` is deleted at startup (with its `-wal` and `-shm` files). A migration cannot encrypt old rows because it runs before anyone enters a master password, and the old file holds fake data only. The **Create vault** screen sets the master password and the fake demo entries are seeded into the new vault once.
3. **Argon2id package.** `Konscious.Security.Cryptography.Argon2`, which is managed code with no native binaries. AES-GCM, HKDF, and randomness come from .NET.
4. **Tag colors.** Tag colors are metadata. They live in one `vault_blob` row (kind `tag-colors`) sealed with the metadata key under its own envelope kind, instead of a plaintext table.
5. **Summary flags.** `hasPassword` and `hasNotes` are stored inside the metadata payload, so the list never opens a secret envelope.
6. **Master password only.** There is no recovery key. The vault has exactly one credential. The create screen warns that a forgotten master password cannot be recovered.
7. **Password change.** Changing the master password re-checks the current password, makes a new salt, and wraps the same vault key again in one transaction; entry envelopes are not changed.

## Consequences

- Real credentials are still not allowed until the envelope and key lifecycle is reviewed (pause point in Milestone 2).
- Search, filter, sort, and tag-color pruning work on decrypted metadata in memory; there is no SQL on protected fields.
- A forgotten master password makes the vault and all its copies unreadable. The independent off-app copy protects against disk loss, not against a lost password.
- The attack surface has one credential instead of two, and the review covers one wrapping path.
- Old copies kept elsewhere still open with the old password after a password change ([threat T09](../threat-control-matrix.md)).

## Alternatives considered

- **Convert the old plaintext file in place on first unlock** — rejected: more migration code for fake data and a window where plain and encrypted data coexist.
- **Optional recovery key** — rejected: a second high-value secret and an extra wrap and unwrap path to build and review, for a vault that holds fake data until reviewed.
- **NSec (libsodium) or Isopoh for Argon2id** — rejected: a native binary or a larger surface for no gain here.
- **SQLCipher for the whole file** — rejected earlier ([ADR 0002](0002-per-entry-encryption.md)): per-entry envelopes also protect replicas and allow lazy secret unlock.
