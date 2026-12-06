# KeyHolder

This repository defines the architecture for a small Windows password vault that works offline. Encrypted SQLite replicas move between hosts only by hand. Each hosted app keeps **one durable replica** next to the app (a temp file exists only during export, then replace).

> **Important:** this is a learning project, not yet a safe replacement for a mature password manager. Use fake data until encryption, replica export/import, and release security have been tested and independently reviewed. Keep real credentials in an established product such as Bitwarden, 1Password, or KeePassXC.

## Chosen architecture

| Part | Choice | Purpose |
|---|---|---|
| Desktop UI | .NET 10 LTS, C#, WPF, MVVM | Windows-native personal application |
| Local working data | SQLite | Transactional offline vault |
| Protection | Argon2id, a random vault key, HKDF-SHA-256, and AES-256-GCM | Separately encrypt searchable metadata and secret fields before disk |
| Host transfer | Manual encrypted SQLite replicas | Move vault copies between hosts by hand |
| Local replica | One durable file + temp during export | Safe replace without a second long-lived local copy |
| Tests | xUnit | Verify domain rules, cryptography, and replica restore |

There is no Cloudflare R2, Worker, D1, KV, Git sync, background sync, or server-side database in version 1.

## Entry model

```text
entry
  id
  metadata_envelope
    title                 ← only mandatory field
    username
    email
    url
    d-tags                ← Record type
    s-tags                ← Security Tags (category / risk)
    importance            ← optional number for sort
  secret_envelope
    password
    notes
```

`d-tags` and `s-tags` are two separate free-text tag lists (no fixed dictionary).
Examples: d-tags `Email`, `Account`; s-tags `Finance`, `Sensitive`.
Each tag name can have a color (one color per name and list, shared by all entries).

Version 1 also supports:

- **search** on a customizable list of 1–6 fields (title, username, email, URL, d-tags, s-tags)
- **filter** by d-tags and by s-tags
- **sort** by name, date, or importance

Both envelopes are encrypted at rest. Unlocking derives separate metadata and secret keys from the vault key:

```text
Vault key
   ├── HKDF("metadata-v1") ──► metadata key
   └── HKDF("secrets-v1") ───► secret key
```

The app unlocks metadata after unlock for search, filter, and sort. Passwords and notes stay encrypted until needed. The password box always shows `••••••••`; it does not show the real password length.

```text
Click Reveal or Copy
        ↓
Decrypt selected entry's secret envelope temporarily
        ↓
Display briefly or place password or notes on clipboard
        ↓
Hide display and clear temporary value
        ↓
Clear owned clipboard value after timeout
```

Milestone 2A adds an optional password-only **Transmit** button next to **Copy**.
It minimizes KeyHolder, waits 750 milliseconds, verifies that the previously active top-level window and process regained the foreground at an equal or lower Windows integrity level, and sends only the password through Unicode `SendInput`.
It does not use the clipboard, force focus, elevate KeyHolder, press Tab or Enter, or submit the target form.
See [ADR 0014](docs/adr/0014-password-auto-type.md).

## Replica workflow

```text
Edit on host A
        ↓
Export to temp SQLite → check → replace durable replica
        ↓
Copy durable replica by hand to host B
        ↓
User approves import
        ↓
Check replica, restore to temporary DB, keep rollback
        ↓
Replace working vault on host B
```

Whole-vault replacement is used instead of field merging. Edit on one host at a time: export, move the file, import, then edit on the other host. Keep an independent encrypted copy outside the app folder for important data.

## Documents

- [Architecture](docs/architecture.md) — system structure, entry model, one durable replica
- [Envelope format](docs/envelope-format.md) — encrypted envelope, context, and vault header bytes
- [Step-by-step data flows](docs/data-flows.md) — local use, search/filter/sort, export, import, restore
- [Security model](docs/security-model.md) — assets, threats, limitations, and verification checklist
- [Threat-control matrix](docs/threat-control-matrix.md) — plain-language controls mapped to threats and deliberate simplifications
- [Implementation roadmap](docs/roadmap.md) — learning milestones and acceptance criteria
- [Architecture Decision Records](docs/adr/README.md) — recorded product and design choices

## Solution layout

```text
KeyHolder.sln
Directory.Build.props           # shared analyzers, nullable, lock files, warnings as errors
global.json                     # pinned .NET SDK
.vsconfig                       # Visual Studio workload recommendation
.github/workflows/ci.yml        # Windows restore/build/test + main-branch artifact
src/
  KeyHolder.Domain/             # entries, validation, search/filter/sort, lock policy, repository interfaces
  KeyHolder.Cryptography/       # narrow, reviewed boundary: password generator, Argon2id/HKDF/AES-256-GCM envelopes, vault key wrapping
  KeyHolder.Infrastructure/     # SQLite repository + migrations, in-memory repository, fake-data seeder
  KeyHolder.Desktop/            # WPF views, view models (MVVM), clipboard/idle/session adapters
tests/
  KeyHolder.UnitTests/          # domain, generator, and layer-rule tests
  KeyHolder.IntegrationTests/   # SQLite and in-memory repository contract, migrations, rollback
  KeyHolder.Desktop.Tests/      # view model tests (no window needed)
docs/
```

Build and prove the offline vault first (including search, filter, and sort), then add encrypted storage and guarded password Auto-Type before durable-replica export/import. Keep host transfer manual in version 1.

## Development

Milestones 0, 1, 2 (encrypted local vault), and 2A (guarded password Auto-Type) are implemented. The application starts locked. On first run it shows **Create vault**: you choose a **master password** and the app creates an **encrypted** vault in `%LOCALAPPDATA%\KeyHolder\vault.sqlite` filled with **fake demo data** (see [ADR 0015](docs/adr/0015-encrypted-vault-format.md) and the [envelope format](docs/envelope-format.md)). The old plaintext `working.sqlite` from Milestone 1 is deleted at startup. Only the master password opens the vault: **there is no recovery key, so a forgotten master password cannot be recovered.** A warning banner is always visible. Do not enter real credentials until the envelope and key lifecycle has been reviewed.

What is new in Milestone 2:

- Create vault and Unlock screens with a master password (Argon2id, random vault key, HKDF, AES-256-GCM envelopes; metadata and secrets are encrypted separately)
- **Change master password** button above **+ New entry** in the left panel; it re-checks the current password and rewraps the vault key without touching entries
- searching, filtering, and sorting use unlocked metadata only; Reveal and Copy open only the selected entry's secret envelope

What is new in Milestone 2A:

- **Transmit** next to **Copy** in the password row types only the selected password into the previously active window, without the clipboard (see [ADR 0014](docs/adr/0014-password-auto-type.md))
- before decrypting, it checks that the other window can be inspected and does not run at a higher Windows integrity level; after minimizing and a fixed 750 ms wait it re-checks the same window, process, and integrity level, and it never retries a zero or partial send

What works from Milestone 1:

- create, edit, and delete entries; title is required, everything else is optional (username, email, URL, d-tags, s-tags, importance, password, notes)
- search in 1 to 6 chosen fields, filter by d-tags and s-tags, sort by name, date, or importance
- a random password generator in the editor
- idle (5 minutes) and Windows-session locking; locking clears the list, search, editor draft, revealed values, and the app's clipboard value
- the password always shows `••••••••`; Reveal (10 s) and Copy (20 s clipboard timeout) read only the selected entry's secret on demand; the notes have their own Reveal and Copy buttons with the same timing
- a status-bar indicator for changes since the last replica export (the export itself arrives in Milestone 3)

The demo data is created once, when the vault is created. To start over (this also forgets the master password), close the app and delete `%LOCALAPPDATA%\KeyHolder\vault.sqlite`.

#### Manual smoke checklist

0. First launch: **Create vault** asks for the master password twice (at least 12 characters; mismatches and short passwords show an error) and warns that it cannot be recovered. After creating, ten `Fake ...` entries appear. Lock, then unlock: a wrong password shows one generic error; the right one opens the vault. Open `vault.sqlite` in a hex or text viewer: no titles, tags, passwords, or notes are visible.
1. Launch and unlock with the master password: ten `Fake ...` entries appear and the status bar shows "No local changes".
2. **New entry** with only a title: it saves and shows the default key icon in the list and details; an empty title shows an error and does not save. Open the editor again: pick another icon and an icon color under the tag editors, save, and check the 40×40 icon in the list and before the details title.
3. Edit it (importance, a generated password), save; then delete it and confirm. The status bar now shows "Changed since last replica export".
4. Tags: in the editor (it covers the whole vault area, in two columns) press **+** under **Record type** or **Security category**. The add panel opens; **OK** stays dimmed for an empty or invalid name (commas, semicolons, duplicates, more than 50 characters). Choose an existing tag from the first dropdown (its name and color are filled in) or type a new name, pick a color, press **OK**. The tag appears in its color with a **-** button, and **+** is below it. Check that the dropdowns are dark and readable. Save: the tag has the same color in the list line, the detail chips, and the **Filter by tags** list. Change a tag's color on one entry and check that it changes on every entry. Remove a tag from the last entry that used it (or delete that entry): it disappears from the editor dropdown and from filters. **Cancel** in the editor discards new colors.
5. Close and reopen the app: your changes are still there and the demo data was not added again.
6. Search for `bank`; open **Search in** and add d-tags or s-tags to search them; the last checked field cannot be unchecked.
7. Filter by an s-tag such as `Finance`, add a d-tag, then **Clear filters**.
8. Sort by Name, Date, and Importance, with and without **Descending**.
9. Select an entry: the password shows `••••••••`. **Reveal** shows it for about 10 seconds; **Copy** puts it on the clipboard, which clears after about 20 seconds. The notes row has the same **Reveal** and **Copy** buttons.
9a. **Transmit (Milestone 2A).** Open Notepad and click in its text area. Switch to KeyHolder (do not close Notepad), select an entry and hover over **Transmit**: the tooltip reads "Click in the password input field first, then press this button." Press it: KeyHolder minimizes, and after about a second Notepad receives exactly the entry's password (including any non-ASCII characters) with no Tab, Enter, or newline. The clipboard is unchanged (paste elsewhere to check it still holds your previous content) and the password was not revealed in KeyHolder.
9b. **Transmit refusals.** (a) With every other window closed or minimized, press **Transmit**: KeyHolder shows "No other window to type into..." and nothing is typed. (b) Start Notepad **as administrator**, click in it, switch to KeyHolder, press **Transmit**: KeyHolder stays visible and says the other window runs with higher privileges; nothing is typed. (c) Click in Notepad, switch to KeyHolder, press **Transmit** and immediately switch to a different window before the 750 ms pass (for example with `Alt+Tab`): nothing is typed and KeyHolder returns with "the active window changed". (d) The **notes** row has no **Transmit** button.
10. Layout: the vault has three panels (tools, entry list, details). Expand Search, Sort, and Filter: the window grows until everything fits without scrollbars. Shrink the window by hand (or use a small screen): scrollbars appear only in the panel that overflows, and the window does not shrink on its own. Press **+ New entry**: the editor replaces the three panels, Title has the cursor, and the form has two columns; **Cancel** brings the panels back. Check that the scrollbars are dark and thin, including in the list and in dropdowns.
10a. **Change master password** is the first button in the left panel, above **+ New entry**. Press it: a full-area form asks for the current, new, and confirm password; a wrong current password or a mismatch shows an error and changes nothing. After a successful change the status bar shows "Changed since last replica export". Lock and unlock: the old password fails and the new one works.
11. Press **Lock**, then Unlock: the search box, selection, and revealed values are gone.
12. Unlock and wait 5 minutes without touching the mouse or keyboard, or press `Win+L`: the vault is locked when you return.

Requirements:

- Windows 11;
- .NET 10 SDK matching [`global.json`](global.json) (currently 10.0.402, with feature-band roll-forward);
- Visual Studio 2026 with the .NET desktop development workload, **or** VS Code / Cursor with the C# Dev Kit extension, **or** the `dotnet` CLI alone.

### CLI

```powershell
dotnet restore KeyHolder.sln
dotnet build KeyHolder.sln --configuration Release --no-restore
dotnet test KeyHolder.sln --configuration Release --no-build --no-restore
dotnet run --project src/KeyHolder.Desktop/KeyHolder.Desktop.csproj
```

On CI hosts the restore step uses `--locked-mode` so package versions must match the committed `packages.lock.json` files.

The solution can be restored and compiled from non-Windows hosts because the desktop project enables Windows targeting, but the WPF application itself runs only on Windows.

### Visual Studio 2026

1. Open [`KeyHolder.sln`](KeyHolder.sln). If workloads are missing, accept the prompt driven by [`.vsconfig`](.vsconfig).
2. Set **KeyHolder.Desktop** as the Startup Project (right-click → Set as Startup Project).
3. Press `F5` or **Ctrl+F5**. The Desktop project includes [`Properties/launchSettings.json`](src/KeyHolder.Desktop/Properties/launchSettings.json) so the Project profile launches without extra configuration.
4. Run tests from **Test Explorer** (`Ctrl+E, T`).

### VS Code / Cursor

1. Install the recommended extensions when prompted (C# Dev Kit, C#, .NET Install Tool). Or open the Extensions view and search for the IDs listed in [`.vscode/extensions.json`](.vscode/extensions.json).
2. Open this folder as the workspace root so `KeyHolder.sln` loads (see `.vscode/settings.json`).
3. Open the **Testing** view (beaker icon in the Activity Bar). After the solution finishes loading, expand `KeyHolder.UnitTests` and `KeyHolder.IntegrationTests`, then run all tests or a single test with the play buttons.
4. Or run the default test task: **Terminal → Run Task… → test** (or **Run Test Task**). That builds Debug and runs `dotnet test` for the whole solution.
5. To debug a test: open the test method, set a breakpoint, then use **Debug Test** above the `[Fact]` attribute (CodeLens) or the debug icon in the Testing view.

Launch the app with **Run and Debug → KeyHolder.Desktop**, or `F5` after selecting that configuration.

### CI workflow

The workflow lives at [`.github/workflows/ci.yml`](.github/workflows/ci.yml). On every push, pull request, and manual dispatch it restores with locked packages, builds Release, and runs all tests on `windows-latest`. On **push to `main`** it also publishes the Desktop app (`win-x64`, framework-dependent) and uploads the `KeyHolder-win-x64` artifact. Download it from the completed Actions run (**Artifacts**). Running the published build requires the .NET 10 Desktop Runtime.

**Validate the same commands locally (fastest feedback):**

```powershell
$env:CI = "true"
dotnet restore KeyHolder.sln --locked-mode
dotnet build KeyHolder.sln --configuration Release --no-restore
dotnet test KeyHolder.sln --configuration Release --no-build --no-restore --verbosity normal
dotnet publish src/KeyHolder.Desktop/KeyHolder.Desktop.csproj -c Release -r win-x64 --self-contained false -o artifacts/KeyHolder /p:RestoreLockedMode=false
```


Or run the VS Code / Cursor task **ci**, which sets `CI=true` and runs the Release test path.

**Validate through GitHub Actions:**

1. Push to `main` (or open a PR) on a GitHub remote. PRs run build/test; pushes to `main` also publish the Desktop artifact. You can also use **Actions → CI → Run workflow** (`workflow_dispatch`); artifact upload still requires a push to `main`.
2. From a machine with the GitHub CLI: `gh run list --workflow=ci.yml` then `gh run watch`, and `gh run download` for the artifact.
3. Optional local runner simulation with [act](https://github.com/nektos/act): because this job uses `windows-latest` and WPF, prefer host mode rather than a Linux container — `act -P windows-latest=-self-hosted -W .github/workflows/ci.yml`. That still depends on act/Node being installed and is a looser approximation than GitHub’s Windows image; prefer the CLI commands above for day-to-day checks.

Project dependencies point inward:

```text
Desktop ──► Infrastructure ──► Domain
   │               │
   └───────────────┴────────► Cryptography

Domain and Cryptography do not reference UI, infrastructure, or each other.
```

[`Directory.Build.props`](Directory.Build.props) enables nullable reference types, recommended .NET analyzers, deterministic builds, code-style enforcement, package lock files, and warnings as errors. [`.editorconfig`](.editorconfig) supplies formatting and IDE analyzer severity.
