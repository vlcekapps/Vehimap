# SQLite Restore Recovery

## Contract

This checkpoint addresses interrupted **backup restoration of a readable SQLite dataset**, including a restore into an initially empty root. It does not authorize automatic repair of an arbitrary corrupt database and does not claim power-loss atomicity or beta readiness. No database schema, vehicle package or `.vehimapbak` format changes are required.

1. Validate incoming attachment paths and write the incoming dataset in a separate staging root. Reload and compare every entity and setting before touching live files.
2. Take a SQLite online safety snapshot (including committed WAL pages) and copy existing attachments into `data/import-backups/<operation-id>/`. Reject linked attachment descendants. The operation ID is a generated GUID, not an archive-supplied path.
3. Publish `.restore-journal.json` before replacing live attachments or the database. The versioned envelope checksums its payload, the safety database and the complete attachment tree. Journal writes use a sibling temporary file, flush-to-disk and rename.
4. Install staged attachments and copy the staged database through SQLite's backup API. This avoids renaming a live WAL database underneath existing SQLite connections.
5. Publish the committed journal state only after both operations succeed. Remove the journal last. Keep the safety copies after success.

Cancellation before the commit marker rolls back; after the commit marker the restore is complete. An error during rollback leaves the journal and safety copies in place. Application SQLite loads/saves, backup export and vehicle package imports share `.storage.lock` with restore; another cooperating access fails rather than seeing mixed state. The lock file deliberately remains after release to avoid separate lock-file identities on Unix. The active data root must be writable. Before an ordinary desktop replacement, compare the loaded SQLite baseline with the current rows and settings under this lease. A missing database or a changed dataset requires reload. This compares data, not attachment bytes or unrelated concurrent writes by tools ignoring the lease.

Before rollback, verify the safety snapshot including the complete attachment tree. If the live tree already matches, keep it. Otherwise prefer renaming the independently verified original tree from `replaced-attachments`. If that tree is missing or changed, stage a fresh copy from the safety snapshot before replacing any live files. Never rename or consume the safety snapshot itself.

Until a successful reload, a pending journal blocks a second restore. A committed ordinary restore must still have a database and attachment directory before the journal can be retired. If cleanup or refreshing the session fails after commit, report that the data was installed, not that replacement failed. Keep the data folder intact and restart rather than repeating the restore.

## Ordinary restore and automatic copies

After the first confirmation, read the selected archive once. Count distinct missing managed references using normalized paths. Do not query external files for this check or supply missing content from the destination. An invalid managed path fails before replacement. Only an ordinary desktop restore offers a second explicit confirmation for absent files. Its default action cancels without replacing any data. On acceptance, install the same bundle, not another read of the path. Review Audit for affected records. After commit, cancellation or failure of the health check must not imply rollback. A change of application language requires a restart to update all UI text.

Both archive exporters copy relative to the archive root: `attachments/data/test.pdf` and `attachments/test.pdf` are distinct. Migration copies walk one directory at a time and reject links. Health checks verify existence at each distinct managed path, not file contents. A foreign pre-migration path in restored settings is not a local backup. Only direct children of the active root's appropriate backup directory may be used for stored backup links.

Retention runs only after a new automatic export without missing managed attachments and successful metadata persistence. Only exact `Vehimap_auto_yyyy-MM-dd_HH-mm-ss[.fffffff].vehimapbak` names with valid timestamps in `auto-backups` are eligible. These names are reserved; a manual copy with the exact same naming convention cannot be distinguished. The new copy counts towards the limit. A skipped run, partial export or failed cleanup may leave more copies than the limit. Keep extra free space and investigate persistent missing-file warnings rather than relying on pruning.

Single-vehicle imports save under the same lease but use a separate attachment journal, not the full-restore rollback procedure. See [IMPORT-SAFETY.md](IMPORT-SAFETY.md).

## Emergency Restore Of An Unreadable Database

Managed mode alone does not imply a file: starter documents can have no attachment path. An empty path needs no file. A non-empty managed path must still resolve to an included file before any replacement is allowed.

The desktop shell offers **File -> Emergency restore from backup** only after a failed initial load and a separate probe of the same data root. A bad database header, corrupt SQLite content or an unsupported schema can qualify. Missing files, a busy lease, pending storage operations or an inconclusive probe do not themselves authorize replacement. Ordinary editing and import stay disabled. This is not a repair tool: choose a known-good, complete backup, check the source and destination and confirm replacement. Cancel has initial focus.

1. Recheck the confirmed target before unpacking the backup in isolation. Never replay a journal supplied in a backup. Acquire the live storage lease and reject pending operations **before** creating a new staging directory. Stage and verify the replacement as above, including every referenced managed attachment. External attachment paths are not file contents. Consolidate the staged database so it does not depend on a separate WAL.
2. Under the storage lease, recheck the failure and compare the database and sidecar fingerprints with the initial probe. Abort on a mismatch. Write a version 2 journal with per-file hashes and an attachment tree hash. Version 1 remains the normal restore protocol.
3. Move the originals (`vehimap.db`, any `-wal`, `-shm`, `-journal` and the managed attachments directory) to `data/import-backups/<operation-id>/` before installing the staged pair. After commit keep these files as evidence, **not** as a verified usable backup. Reload the confirmed root. If cleanup or reload is blocked, restart without repeating the restore.
4. On an uncommitted restart verify all originals wherever the interrupted moves left them. Move incoming files aside and move the originals back; another interruption can repeat this rollback. Expect the original startup error to return. Do not initialize a blank database or automatically retry replacement.

After an installation failure the desktop probes again. Only the same verified target permits a retry. If the probe fails or the fingerprint differs, the startup hint and recovery action are withdrawn. Restart with the data folder intact. An invalid archive or missing managed attachment does not itself revoke the original selection. Hash the original attachment tree before making the safety directory; if publishing the journal fails, only the new, still-empty directory may be discarded.

## Reload Without Initialization

The desktop resolves portable vs. system storage once per session. A successful load or a positive damaged-database probe makes further SQLite loads existing-only. A manual or background refresh still recovers pending journals under the lease, but cannot create a missing root or database, or interpret newly arrived TSV/INI files as active data. A genuinely fresh launch remains distinct: there is no persistent marker for a disappeared volume. An orphaned WAL, shared memory file or rollback journal blocks initialization, migration and ordinary replacement even on first launch.

On reload failure, suspend editing, clear projections, stop background retries and keep the original location available in **File -> Data loading error details**. Restore access to the original location before F5. A successful retry attempts to reselect the vehicle and tab. A probe does not create an absent root. Do not treat an unavailable drive as permission to replace a damaged database.

Both restoration modes report pending rollback separately from post-commit cleanup. The former needs the journal and original files to finish recovery. The latter must not reinstall the backup. Preserve the folder and restart as instructed. A failed cleanup or reload is not a reason to run the replacement again.

## Windows UI check

With Appium Windows running locally on port 4725, close Vehimap and run `pwsh -File dotnet/build/Test-DotnetWindowsUi.ps1 -Profile Recovery` from the repository root. It uses isolated copies to check normal startup focus, a deliberately unreadable database and canceling a vehicle deletion from a modal detail. The damaged fixture verifies the accessible error and matching localized File menu action, blocks ordinary import and leaves the fixture intact. The deletion check exercises the shared confirmation dialog on Windows, not the native backup picker.

Both restore confirmations show the backup file and destination. The initial focused action cancels. Tab reaches the read-only review text and the next Tab reaches the restore action. Headless checks exercise these dialogs directly. Still check spoken feedback, the file picker, refusal of incomplete backups and successful replacement manually with disposable data and NVDA/Narrator.

## Restart And Recovery

- For normal restores, an uncommitted journal restores the safety database and a **copy** of the safety attachments. The copies are never consumed. Interrupted incoming attachments are retained in the safety directory rather than deleted.
- Recovery can itself be interrupted and repeated. A committed journal only needs final cleanup; it must not roll back a successful restore.
- Recovery runs before migration and normal SQLite loads, including the missing-database case. A save which encounters a journal performs recovery but rejects the caller's stale dataset and requires reload.
- Missing, changed or malformed recovery evidence fails closed. Health diagnostics return a localized error while a journal is pending. The database is not silently reset.
- If the root was originally empty, uncommitted newly installed SQLite files are quarantined together in the safety area; normal startup can then initialize an empty database. Existing safety copies, active attachments and any legacy input are not automatically deleted.

If recovery cannot finish, close Vehimap and preserve the **entire data folder**, including SQLite WAL/journal files, `.restore-journal.json`, `import-backups`, attachments and any `.restore-*` staging directories. Do not delete the journal to force startup, downgrade to a binary that does not understand this journal, or mix individual database/attachment files from different copies.

The durable journal and flush calls improve recovery ordering, but process termination is not a physical power-cut test. Filesystem directory-entry durability, faulty disks and network filesystems need separate fault testing. Free space must accommodate the existing safety copy, incoming staging and, during rollback, an additional copy of attachments.

## Volume Capacity

If space runs out, close Vehimap, free space on the affected volume **outside** the data root, then restart and verify the vehicle and its managed documents before retrying. Do not remove the journal. A failed operation can discard its own incomplete safety directory **before** journal publication or its own uninstalled attachment scratch copy during rollback. Cleanup is best effort, never a sweep of previous attempts. The published safety copy is retained. A kill or a filesystem that rejects deletion can still leave working files behind.

The normal compatibility suite limits SQLite pages during online backup and checks the localized capacity error, the original destination and retry. It also interrupts rollback twice, checking for scratch leaks and preservation of unrelated files. These are not volume tests.

For the volume test, manually run **Vehimap Windows restore capacity** (`restore-capacity.yml`) on GitHub Actions. This read-only workflow does not package or publish a release. It creates a new 128 MiB VHDX on a disposable hosted Windows runner. The worker accepts only the expected small, marked NTFS volume. There is no fallback to the runner's primary volume or the developer's data. Do not change the guards to point at a real drive.

The test uses synthetic data and a bounded filler file to leave approximately 2 MiB free. It checks refusal of a 4 MiB staged attachment and failure copying the original 4 MiB attachment before journal publication. A larger SQLite replacement that cannot fit and cancellation after database installation must both restore the verified original attachments **before** freeing space. A fifth case (`rollback-copy`) deliberately sets the moved tree aside, forcing the copy fallback. Only in that case must two more loads fail without consuming the safety copy or leaking scratch directories. After releasing space, verify original rows and attachment bytes, then retry and verify incoming data.

For emergency replacement the probe starts with an unreadable database, three raw sidecars and a managed attachment. It exhausts space while staging a 4 MiB attachment or a database containing a 6 MiB setting. A third case triggers rollback by attempting a separate 4 MiB write after replacement but before commit. This is a real NTFS allocation failure, **not** a failed journal write: a small journal may fit in an NTFS file record. Verify all five originals byte for byte before releasing space and again in the safety directory after retry. Check the incoming dataset and attachment separately. This does not simulate power loss, metadata exhaustion or device faults.

## Automated Evidence

`SqliteRestoreRecoveryTests` is part of `SqliteStorageCompatibilityTests`, so both the normal solution test run and the existing storage nightly gate execute it. The compatibility test assembly has a small test-only executable entry point; it is **not** shipped in desktop/mobile artifacts and has no production environment-variable kill switch.

The parent test starts the child on marked synthetic roots under the system temporary directory, waits for an explicit checkpoint, kills that exact child process, then restarts storage and compares the database and attachment bytes. A child that exits early, never reaches its checkpoint or fails to terminate makes the test fail. Normal xUnit test execution is unchanged.

Covered boundaries:

- Emergency replacement: six termination points including commit, two additional terminations during rollback, stale database/sidecar rejection, unsupported schema, incomplete backups, cancellation, pending imports and a cleanup failure after commit.
- Four injected disk-full I/O exceptions before and during replacement, followed by a retry. This does not reproduce an actually full volume or power failure. The desktop controller test exercises cancel, confirm and reload using a real SQLite backup with stubbed dialogs.

- Journal prepared; old attachments removed; new attachments installed; database installed; commit marker written, for every combination of an existing/missing database and existing/missing attachments.
- A second termination during rollback after database restoration, after removing incoming attachments and after restoring original attachments.
- Changed database/attachment copies, malformed journal, altered commit flag/checksum and an attempted journal path escape.
- Stale save rejection after recovery, access exclusion during a lease, linked attachment rejection and full staged row verification.
- Existing WAL snapshot, ordinary cancellation rollback, SQLite schema guard, old backup import and vehicle package regression tests remain active.

```powershell
dotnet test dotnet/tests/Vehimap.Tests.LegacyCompatibility -c Release
pwsh -NoProfile -File dotnet/build/Test-DotnetStorageNightlyGate.ps1 -RuntimeIdentifier win-x64
```

Implementation references: [Microsoft.Data.Sqlite online backup](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/backup), [SQLite guidance on backup, WAL and unsafe file replacement](https://sqlite.org/howtocorrupt.html).
