# Envelope and vault header format (version 1)

This file is the byte-level specification for the encrypted vault from Milestone 2.
The code in `KeyHolder.Cryptography` and `KeyHolder.Infrastructure` must match it exactly.
Read it with [architecture](architecture.md) section 4 and [ADR 0015](adr/0015-encrypted-vault-format.md).

## 1. Algorithms

| Job | Algorithm |
|---|---|
| Password key | Argon2id (version 0x13), 32-byte output |
| Key separation | HKDF-SHA-256, empty salt, 32-byte output |
| Encryption | AES-256-GCM, 96-bit nonce, 128-bit tag |
| Randomness | .NET `RandomNumberGenerator` for the vault key, salt, and every nonce |

Callers never choose the algorithm, key size, nonce, or HKDF context.

## 2. Keys

```text
master password (UTF-8) + salt + KDF parameters ──► Argon2id ──► password key (32 bytes)
password key ── AES-GCM (kind 4) ──► wrapped vault key
random vault key (32 bytes)
    ├── HKDF-SHA-256(info = "metadata-v1") ──► metadata key
    └── HKDF-SHA-256(info = "secrets-v1") ───► secret key
```

The password is normalized to Unicode NFC and encoded as UTF-8 before Argon2id, so the same visible password always gives the same key.
The two `info` strings are exact ASCII and are part of format version 1.
Never change them without a format upgrade.
The master password is never stored.
The metadata key lives while the vault is unlocked.
The secret key is derived for one secret action and zeroed right after.

## 3. Envelope bytes

```text
offset  size  field
0       1     format version (1)
1       1     algorithm (1 = AES-256-GCM)
2       12    nonce (new random value for every seal)
14      n     ciphertext (same length as the plain text)
14+n    16    authentication tag
```

The shortest valid envelope has 30 bytes (empty plain text).
Every envelope has an upper size limit of 1 MiB when parsed.

## 4. Authenticated context (associated data)

The associated data is not stored in the envelope.
The reader rebuilds it from where the envelope was found:

```text
"KeyHolder"            9 bytes, ASCII
format version         1 byte (1)
vault id               16 bytes (RFC 4122 big-endian GUID order)
entry id               16 bytes (all zero when the envelope belongs to no entry)
kind                   1 byte
schema version         4 bytes, unsigned big-endian (1)
```

| Kind byte | Name | Entry id | Key | Stored in |
|---:|---|---|---|---|
| 1 | metadata | the entry's id | metadata key | `entry.metadata_envelope` |
| 2 | secret | the entry's id | secret key | `entry.secret_envelope` |
| 3 | tag-colors | zero | metadata key | `vault_blob.envelope` (row kind `tag-colors`) |
| 4 | vault-key-wrap | zero | password key | `vault.wrapped_vault_key` |

Because the context is checked, an envelope moved to another entry, vault, kind, or schema version fails authentication.
The vault id, entry id, and kind are also visible in SQLite as ordinary technical columns.

## 5. Plain-text payloads

Payloads are UTF-8 JSON objects with a numeric `v` (payload version, 1).
Readers reject unknown payload versions and unknown fields.

- **metadata:** `title`, `username`, `email`, `url`, `dTags`, `sTags`, `importance`, `icon`, `iconColor`, `hasPassword`, `hasNotes`. The two flags let the list show indicators without opening the secret envelope.
- **secret:** `password`, `notes`.
- **tag-colors:** a list of `{ kind, name, color }`.
- **vault-key-wrap:** the raw 32-byte vault key (not JSON).

## 6. Vault header

The `vault` row holds:

| Column | Content |
|---|---|
| `id` | random vault id (GUID, text) |
| `crypto_version` | 1 |
| `kdf_parameters` | text `argon2id;v=19;m=<KiB>;t=<iterations>;p=<parallelism>` |
| `salt` | 16 random bytes |
| `wrapped_vault_key` | one envelope of kind 4 |

Default parameters for new vaults: 64 MiB (`m=65536`), 3 iterations, parallelism 2.
When the header is read, the app rejects any value outside these bounds before running Argon2id:
memory 1024 to 1048576 KiB, iterations 1 to 16, parallelism 1 to 16, salt exactly 16 bytes.

Changing the master password makes a new random salt and a new kind 4 envelope for the same vault key, in one transaction.
Entry envelopes are not touched.

## 7. Rejection rules

A reader must reject, without returning any plain text:

- an unknown format version or algorithm
- a length below 30 bytes or above the limit
- an authentication failure (wrong key, wrong context, or any changed bit)
- an unknown payload version or unknown payload field
- header values outside the bounds above

The error for a wrong master password is one generic message and does not say which part failed.

## 8. Tests that pin this format

- RFC 5869 HKDF-SHA-256 and RFC 9106 Argon2id known-answer tests.
- Random seal/open round trips and unique-nonce checks.
- Every single-bit change of an envelope is rejected.
- Swapping kind, entry id, or vault id is rejected.
- Truncated and unknown-version envelopes are rejected.
- Raw-file inspection of `vault.sqlite` finds none of the fake titles, tags, passwords, or notes.
