# ContentPatcher v2 — Runtime Isolation Plan

Status: **planning only — NOT READY for provisioning/execution.** No user, ACL, copy or game has been
created. `allow_runtime_launch` remains false.

This document preserves the isolation investigation; the runtime design and asset inventory are in
`CONTENTPATCHER-V2.md`.

## Architecture

Dedicated local standard user + targeted NTFS ACLs + physical disposable game copy:

```
<test profile>\AsherEffectTest\game
```

The user is never an administrator. GOG, Steam, Staging and personal directories stay readable but
not writable by the test user. The original installation and real saves are never copied into the
test profile.

## Current host findings (2026-12-10)

- `Authenticated Users:(M)` is inherited on the data-drive root, the Steam/GOG library roots, the
  staging root and several personal/test folders on the system drive.
- The user profile has no `Users` ACE but **several subdirectories with inheritance protected**.
- Both drive roots allow creation at the root by authenticated users.
- A separate user is therefore not sufficient without explicit denies and effective-access tests.

## ACL plan (documental; not executed)

Use targeted denies, never `Deny (F)` on a root. `W`/`D`/`DC` block write/delete/delete-child without
removing read/execute. `M` includes write/delete but not ChangePermissions/TakeOwnership.

1. Back up DACL (`icacls /save`), owner/group/flags (`Get-Acl`), with a path→backup map and hashes.
2. Deny `<test-account>:(OI)(CI)(W,D,DC)` on GOG/Steam/Staging and personal directories.
3. Deny `<test-account>:(W,DC)` on the data-drive root and `AD,WD` on the system-drive root.
4. Deny write/delete on the user profile and validate the inheritance-protected subdirectories.
5. Grant full control only on `<test profile>`.
6. Protect the ACL backup directory from the test user.
7. Validate effective access from the test user's session with canaries: create/write/rename/delete,
   ACL change and takeown must be denied; reads of the game must succeed; the test copy/profile must
   allow writes.
8. Restore by removing the explicit denies and applying the saved DACLs; verify owner/flags and the
   canaries. Never delete the backup before verification.

Full commands and the validation matrix are in the phase 9 preflight report.

## Disposable copy

- Source: `<staging root>\<session>\game` (validated) or the GOG installation; read-only.
- Copy physically with `robocopy /E /XJ /COPY:DAT`; no hardlinks/reparse points.
- Keep `DustAET.exe`, `DustAET.real.exe`, `Content/`, `data/`, Asher runtime/SDK/Harmony, active
  mods and `Asher/Mods/config/gameplay.json`; exclude `Asher/AsherLogs`, `Asher/Asher.Backup` and
  uninstall files.
- Add `Asher\Mods\Asher.Patching.ContentPatcher.dll`, `Asher\patches\content-v2.json` and
  `Asher\patches\assets\filter.fxo` (XNA container, not raw FXO).
- Test saves: `<test profile>\Saved Games`; logs: `game\Asher\AsherLogs`.
- Verify critical hashes, zero reparse points, single hardlink entries, and source/profile hashes
  before and after.

## Authorization stages

1. Create `<test-account>` (standard, no Administrators).
2. Apply ACLs after verified backup.
3. Create the disposable copy.
4. Validate effective permissions; abort on any unexpected write.
5. Execute Dust — only with a separate explicit authorization; gate remains false.

No stage authorizes the next automatically.

## Known limitations

- Standard-user ACL is a file boundary, not kernel/process isolation; malicious code would require a
  VM.
- No OS snapshot; rollback relies on ACL backup and the disposable copy.
- `icacls /save` does not capture owner/SACL; inheritance-preserving restore must be tested on a
  canary before touching protected trees.
- A game that does not call `ContentManager.Unload` will not produce a disposal log.
