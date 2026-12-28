# Pre-Beta Code And Test Audit

Date: 2026-09-09. Starting revision: `b2bda32f`.

## Scope And Decision

This is a risk-focused, repository-wide audit checkpoint, not a certification or a claim that every execution path has been proved correct. Inspection started with application code, persistence and update boundaries, then moved to tests and release scripts. The solution includes shared application/domain code, SQLite and legacy import, platform adapters, the desktop and mobile view models, updater, and three test projects. Android device execution and macOS/Linux UI execution are outside this Windows run.

Do not use this document alone to approve beta. The fixes below address reproducible defects. Manual assistive-technology acceptance and the remaining stress/recovery work at the end are still required. No real user data was modified by the audit tests.

## Fixed Findings

| Priority | Finding and correction | Regression evidence |
| --- | --- | --- |
| P2 | After an Appium backend disconnect, test teardown still tried to delete its isolated copy while Vehimap was running. Wait for confirmed process exit; retain the fixture when it remains or cannot be checked. Never kill an unrelated process to make the test pass. | Four pure UI configuration cases cover immediate/delayed exit, timeout and failed status probing. |
| P1 | ZIP backup/package import had no expansion/entry/memory budget, and rejected ZIPs could enter the legacy text fallback. Bound ZIP metadata before allocation, stream extraction into staging, cap legacy text, and route only identified legacy headers to that parser. Validate exports before replacing their destination. | `DataArchiveSafetyTests`, oversized ZIP/text compatibility cases; limits and compatibility in [IMPORT-SAFETY.md](IMPORT-SAFETY.md). |
| P1 | Vehicle packages copied attachments and published shell state before the caller's SQLite save. Import now holds one storage lease through copying and database commit, removes new files after normal failure/cancellation and returns only committed data. | A real failing SQLite trigger after copy, cancellation, old-file preservation, retry and database round-trip in `SqliteImportSafetyTests`. |
| P2 | While package import awaited I/O, another edit/import or tray shutdown could interrupt it. Block competing mutations, shutdown and background settings writes during import; release the UI lock on every completion path. | Delayed success/failure/cancellation in `VehiclePackageImportLifecycleTests`; live Core is a separate normal-start/shutdown check, not an import dialog test. |
| P1 | An interrupted legacy migration could leave a live, empty SQLite database; restart would then skip conversion and archive the legacy input. Convert in a staging root, compare every entity/settings value after reload, then publish a SQLite snapshot before archiving legacy files. | `SqliteStorageFailureTests`: interrupted/incomplete conversion, retry and original-file preservation. |
| P1 | Loading an existing database silently recreated missing schema objects. Reads now use read-only connections and one consistent read transaction; both load and save reject missing/unsupported schema markers instead of repairing them silently. | Missing-table, missing-marker and future-marker tests assert that database bytes remain unchanged. |
| P1 | Backup restore could modify the live database/delete existing attachments before all incoming paths and rows were validated. Stage and validate first, keep the pre-restore copy, then swap attachments with rollback on save failure/cancellation. | Malformed/duplicate paths, invalid rows and injected live-save interruption retain original data and attachments. |
| P1 | Pre-restore `File.Copy(db)` omitted committed WAL pages. Use SQLite's backup API for the safety snapshot. | A live WAL connection commits a changed vehicle; the pre-restore snapshot contains that change. |
| P1 | A missing attachment in an imported vehicle could resolve to an unrelated existing destination file. Reserve collision-free paths even for absent attachments and validate all package owners, metadata and paths before copying anything. | Missing-file collision, mismatched owner/manifest and late malicious path tests. |
| P1 | Lexically contained managed paths could still traverse a junction/symlink or a Windows trailing-dot/space alias. Reject such descendants before resolving/copying. | `ManagedAttachmentPathGuardTests`, including a temporary symbolic link. |
| P1 | Update metadata was not checked against the application's channel; preparation trusted UI eligibility, accepted unsafe asset addresses, and downloads could exceed declared size. Recheck channel/published build, require HTTPS and valid kind/hash, limit received bytes, and propagate user cancellation. Published builds no longer load local manifest overrides. | `UpdateSafetyTests`: wrong channel/metadata, local override, cancellation and oversized chunked transfer. |
| P1 | The archive updater ignored its wait timeout and could overwrite a still-running application, including itself. Abort on timeout, run a copied helper/runtime outside the installation, reject overlapping/linked paths and external entry points, and retain originals for rollback after copy failures. Preserve only the `data` directory, not `database.dll`. | `ArchiveInstallerSafetyTests` and archive install-plan tests. The primary Windows Inno installer flow is unchanged. |
| P1 | Readiness recursively deleted local output even when it contained `app/data`. Reject portable data and linked output roots before building/deleting. Nightly/beta/stable wrappers also now propagate a failed child script exit code. | Isolated PowerShell execution proves portable data survives and a child exit code of 42 reaches the caller. |
| P2 | Localized numeric input accepted malformed grouping and a legacy fallback stripped arbitrary characters. Use strict active-locale parsing in editors; retain tolerant parsing only at existing legacy/read boundaries. Guard conversion range before casting/multiplying. | `NumericInputSafetyTests`, `EditorInputSafetyTests`, existing settings and editing tests. |
| P2 | Reopening/saving miles or gallons could round-trip to a different canonical odometer/fuel volume; canonical money was shown with an incompatible decimal separator. Use one decimal for mile inputs, five for gallon inputs, and localized money on editor load. | Thousands of conversion samples and repeated editor saves preserve canonical values (including 3.12 litres and 1234.56 cost). |
| P2 | Fuel rows missing price or volume biased average price per litre; dated purchases without an odometer were omitted from consumption. Average only paired known values, suppress incomplete segment unit prices, include all dated purchases between usable full-tank endpoints, and reject ambiguous ordering. | Average-price, missing-cost, missing-odometer and ambiguous-date tests in `LegacyFuelAnalysisServiceTests`. |
| P2 | Health diagnostics could report a healthy database with an additional unsupported migration marker, even though runtime loading correctly refused it. Require the same supported schema marker set in diagnostics. | Existing invalid-schema tests now also assert a non-destructive health error. |
| P2 | Very large maintenance intervals could overflow calendar arithmetic or turn the next odometer negative. Bound month arithmetic and use wide addition for service distances; display an invalid-date status instead of crashing. | `CalendarArithmeticSafetyTests`, existing timeline/service-book/projection tests. |
| P2 | Cancel/window-close could reset editor state while an asynchronous save was in progress; a repeated main-window close could bypass an outstanding confirmation. Keep closing/cancellation blocked during these operations. Initialization also retains the UI synchronization context. | Shared lifecycle contract, live normal save/cancel cases and the headless slow-write tests below. |
| P2 | An idle activation pipe client could block future single-instance requests indefinitely, and different user sessions shared pipe names. Bound the message/time, restrict the pipe to the current user and scope names by user/session. | Single-instance idle-client and name-isolation tests. |
| P2 | UI tests returned successfully when Appium was absent. Use explicit skipped facts/theories without configuration and hard failures when a configured/required session cannot start. | `DesktopUiTestConfigurationTests`, default suite counters and separate live gates. |
| P2 | Several editor tests still targeted removed inline workflows, used unscoped duplicate controls, appended to preset values, or attempted to close a disabled owner below a modal. WinAppDriver also typed `15000` as `+řééé` on the Czech keyboard, which the app correctly rejected. Use real dialog entry points, normal Tab navigation, and Ctrl+V fixture input with clipboard readback; dedicated keyboard/cursor tests still send keys. | `Test-DotnetWindowsUi.ps1 -Profile Editors`; failed attempts and reruns are retained separately. The input mismatch was isolated in `dotnet/artifacts/beta-audit/input-diagnostic/input.trx`. |

## Test Evidence

An additional live P2 finding: the five non-vehicle editor footers placed Cancel before Save, but their first-field Shift+Tab handler jumped to Cancel. Forward and backward traversal therefore disagreed. Their footer order now matches Vehicle: Save, Cancel. The source guard checks this order and the live theory checks first-field -> Shift+Tab -> Cancel -> Tab -> first-field -> Tab -> second-field -> Shift+Tab -> first-field. No new focus workaround was added.

Automated commands use synthetic data and separate temporary roots. A skipped UI test is not a pass. Run build/readiness and live UI tests sequentially: a live `testhost` locks its own DLL, so rebuilding that project concurrently fails legitimately.

```powershell
dotnet test dotnet/Vehimap.sln -c Release
dotnet list dotnet/Vehimap.sln package --vulnerable --include-transitive
pwsh -NoProfile -File dotnet/build/Test-DotnetStorageNightlyGate.ps1 -RuntimeIdentifier win-x64
pwsh -NoProfile -File dotnet/build/Test-DotnetNightlyReadiness.ps1 -RuntimeIdentifier win-x64
pwsh -NoProfile -File dotnet/build/Test-DotnetWindowsUi.ps1 -Profile Core
pwsh -NoProfile -File dotnet/build/Test-DotnetWindowsUi.ps1 -Profile Editors
```

The NuGet vulnerability query returned no known vulnerable direct/transitive packages for the 11 solution projects using the configured NuGet source on this date. This is not a security guarantee and does not independently audit native libraries.

Initial successful live Core evidence: `dotnet/artifacts/windows-ui/8cf70ab860714fa0ae61d5d8a7715a83/windows-ui.trx` (6/6, no remaining Vehimap process). The final local nightly results are recorded below. Temporary artifacts are intentionally not committed; the regression tests and repeatable commands are.

Latest verified build: `2.0.0-nightly.local.20260909182554`, Windows x64.

| Check | Result |
| --- | --- |
| Solution build/nightly readiness | Passed with 0 warnings/errors, followed by the final default test run below. |
| Final `dotnet test dotnet/Vehimap.sln -c Release` | 744 unit, 44 compatibility and 28 UI configuration cases passed. The 69 opt-in live cases were explicitly skipped in this default run. TRX files: `dotnet/artifacts/beta-audit/final-verified/`. |
| SQLite storage nightly gate | Passed: 32 selected compatibility cases plus 3 SQLite-only runtime-write cases. |
| License compliance | Passed. |
| Live Editors against the published application | 12/12 passed, no skips, 8 min 13 s; no Vehimap process left after teardown. Evidence: `dotnet/artifacts/windows-ui/956b09868b124690b52da2114783dacd/windows-ui.trx`. Save cases additionally read the committed SQLite values, not just disappearance of the editor. |
| Live Core against the same published application | 6/6 passed, no skips, 3 min 24 s; no Vehimap process left after teardown. Evidence: `dotnet/artifacts/windows-ui/7b2ae7c0815d4012bf7d0c53177ab9d5/windows-ui.trx`. Covers startup, menu, vehicle save/cancel, cursor editing and ComboBox keyboard opening. |
| Inno packaging, metadata and checksum | Passed. Installation/uninstallation was not requested in this run; do not interpret the metadata smoke as a live installer smoke. |

Local application: `dotnet/artifacts/nightly/win-x64/app/Vehimap.exe`.
Installer SHA-256: `147448b7e84ab20862db7b9edf46367921d55647f383410970df3493c04a981f`.
No beta/stable tag or manual public nightly release was created.

## Restore-Recovery Follow-Up

The next checkpoint adds a durable restore journal and 32 additional compatibility cases. These include real process termination at five restore boundaries for all four combinations of database/attachment presence, repeated termination during rollback, corrupted safety evidence, and cooperating storage/copy-operation exclusion. Recovery preserves the original snapshot and rejects stale saves. See [RESTORE-RECOVERY.md](RESTORE-RECOVERY.md) for behavior and support instructions.

Verified local build: `2.0.0-nightly.local.20260909190559`, Windows x64. Nightly readiness passed with 0 warnings/errors, 744 unit, 76 compatibility and 28 UI configuration cases; 69 live cases were explicitly skipped in that default test run. The storage nightly gate passed 64 selected compatibility cases plus 3 SQLite-only runtime-write cases. License compliance passed. Installer packaging/metadata/hash passed; no installation/uninstallation or public release was performed. Installer SHA-256: `cd8799b0853f4401856e43267b88584bcb350e545f481eb492d679f7d3d0209a`.

Live Core first passed 6/6 but produced teardown-only diagnostics: UIA exposed the owner menu as enabled below modal dialogs, so cleanup attempted to find File -> Exit before dismissing those dialogs. Cleanup now checks visible modal windows first and sends Escape before using the owner menu. Five pure configuration regressions cover that decision (33 UI configuration cases total). The repeated live run passed 6/6 in 3 min 35 s, with no teardown diagnostics or remaining Vehimap process: `dotnet/artifacts/windows-ui/7688848de01146e9ac93dc52c6ac236a/windows-ui.trx`. This still does not prove natural shutdown under every failure: the isolated driver retains its force-quit cleanup fallback.

Final solution rerun after the test-helper fix: 744 unit, 76 compatibility and 33 UI configuration cases passed, with 69 opt-in live cases explicitly skipped; TRX evidence is under `dotnet/artifacts/beta-audit/restore-final/`. There were no subsequent production-code changes after the published build above.

## Interrupted Vehicle Import Follow-Up

Package imports now use a separate attachment journal. On restart a committed
vehicle retains its copies; an uncommitted import's directory moves to quarantine
without deleting unrelated files. See [IMPORT-SAFETY.md](IMPORT-SAFETY.md).
Full-backup staging also compares repairs and every schedule change by value
before modifying the live root. This addresses process termination, not a
physical power failure or writers ignoring the storage lease.

On 20 December 2026 the Release solution passed 869 unit, 99 compatibility
and 37 UI configuration tests. The storage gate independently reran 87
compatibility and 34 unit tests, including termination of isolated workers
during import and recovery. The 71 opt-in live UI cases were skipped; this
run did not exercise an installed update or a screen reader. The corresponding
local Windows x64 build is `2.0.0-nightly.local.20261220105631`.

## Numeric And Calendar Boundaries

The desktop cost, fuel and service-book projections propagate unavailable
aggregates instead of treating an overflow as zero or silently skipping a
failed subtotal. Missing source fields retain their existing rules. A failed
price calculation does not invalidate a measurable consumption segment.
Unrepresentable consumption suppresses the overall average and rankings,
not unrelated valid segments. No source data or storage types change.

`AnalysisBoundaryTests` covers decimal overflow and loss of cents, combined
distances beyond a single 32-bit odometer, price and consumption conversion
in US units, localized desktop output and cost exports. A reversed fixture
of 16,001 purchases exercises ambiguous same-day boundaries without a
per-segment scan of all ambiguous dates. Calendar checks include a year-one
cost period without a previous year, a maximum reminder lead time and an
all-day event on the last representable date.

Local verification on 20 December 2026: 880 unit (including 11 boundary
cases), 99 compatibility and 37 UI configuration tests passed. The 71
opt-in live UI tests were not run locally. The SQLite gate passed 87 + 34
of these tests independently. Local Windows build:
`2.0.0-nightly.local.20261220112316` (not a public release number).

Public run [197](https://github.com/vlcekapps/Vehimap/actions/runs/50618857394)
stopped before packaging: the C# raw string for the two release guards used
CRLF in the Windows checkout while the YAML was normalized to LF. Both sides
of the exact comparison now use LF. The publication rules are unchanged.

## Emergency Restore Follow-Up

The desktop now has a separately confirmed backup replacement path for an unreadable or incompatible database. Normal save/import guards stay in place until the confirmed data root loads. [RESTORE-RECOVERY.md](RESTORE-RECOVERY.md) describes the version 2 journal, preservation of original files and what to do if another interruption occurs. The storage gate includes real child-process termination, injected disk-full errors and desktop confirmation/cancellation over a temporary dataset.

Local verification on 21 December 2026: 883 unit, 116 compatibility and 37 UI configuration tests passed; 71 live UI cases were skipped. The storage gate independently passed 104 compatibility and 37 unit cases. The first run exposed a Windows sharing violation in the test worker's checkpoint file. The worker now reports the exact checkpoint over redirected stdout instead, before the parent terminates it. Both reruns passed. Windows x64 local build `2.0.0-nightly.local.20261221074830` passed the published-file license check. No real user database was used for recovery testing.

## Editor Commit And Attachment Follow-Up

- `EditorSaveLifecycleTests.cs` uses real Avalonia dialog bindings with a paused test store for vehicles, history, fuel, documents, reminders, maintenance and repairs. A second Ctrl+S, Esc, window close and a shell discard request must not interrupt or duplicate the write. Separate reminder cases inject an I/O failure and cancellation, check focus, preserved text and yearly repeat selection, then retry. Changing the repeat selection previously rebuilt the list during selection, restoring the old value or recursively updating the binding during teardown.
- `EditorCommitSafetyTests.cs` checks saving a vehicle inside and outside the current search results without replacing saved filter preferences, correct update messages and attachment replacement with the same filename. A failed write must leave the original intact; a successful cleanup must respect other managed and external references. Vehicle deletion removes only identified unused files, never an entire directory tree.
- This is not a filesystem transaction spanning the file copy and SQLite commit. A process kill can leave an unused copy. Do not remove unreferenced files indiscriminately: a user may keep unrelated files in the same folder.

Windows x64, 21 December 2026, local nightly `2.0.0-nightly.local.20261221083922`: 900 unit, 117 compatibility and 37 UI configuration tests passed. The ordinary suite skipped 71 opt-in UI cases. The separate storage gate reran 105 compatibility and 44 unit cases. Package metadata, installer checksum and published-file licensing checks passed; no installer was run. Appium/WinAppDriver then passed startup focus, reminder save and document save (3/3) using isolated portable copies, with no Vehimap process left running. Local TRX evidence: `dotnet/artifacts/windows-ui/0f94d6c2733f4bb68565de936534f1bf/`. These live checks verify ordinary saves; the delayed failure/retry cases ran headlessly, not with a screen reader.

## Concurrent Writes And SQLite Capacity

- The full-table writer previously accepted an outdated session even after a second connection committed changes. The file lease serializes cooperating operations but does not detect intervening commits. Ordinary saves and vehicle package merges now compare the last loaded or committed logical rows with the current rows **inside the SQLite write transaction**, before deleting anything. This covers settings and repair schedule contents as well as vehicle records. No schema, backup or package field was added.
- The in-memory baseline advances only after commit. Working copies preserve it, while temporary backup and restore databases use detached copies. A conflicting save does not merge changes. Copy any unsaved input, verify that the expected database is present, close the editor and reload with F5 before editing again. Explicitly confirmed database replacement is a different workflow.
- `SqliteConcurrentWriteTests` covers an open WAL writer, repeated stale saves, a missing database, copies of repair schedules, a competing update after package file copy, rollback and retry after reload, and saving after restore. `Stale_vehicle_editor_keeps_input_and_does_not_overwrite_newer_settings` exercises both languages over SQLite.
- Limiting page count on a disposable connection forces SQLite itself to report SQLITE_FULL during insertion. The test verifies both localized messages, original rows and retry. This does not fill the physical disk or exercise power loss.
- The comparison is by supported logical values, not file identity, attachment bytes or a revision counter. It does not detect an identical replacement, changes outside the model or an uncooperative filesystem swap. It requires another read of the tables on save and retains a copy of the collection structure and mutable schedule arrays. See the fleet measurements below.

### Windows verification, 21 December 2026

| Scope | Result |
| --- | --- |
| Baseline `2.0.0-nightly.local.20261221083922` | Live `Editors` 12/12 passed, including SQLite readback and keyboard checks, before the concurrent-write changes. Local evidence: `dotnet/artifacts/windows-ui/fd1eec60dddf4543ad2c553bcc59507a/windows-ui.trx`. |
| Release tests | 902 unit, 123 compatibility and 37 UI configuration tests passed. Appium cases are opt-in. The storage gate independently reran 111 compatibility and 46 unit tests. |
| New `2.0.0-nightly.local.20261221091102` | Published license check, installer metadata and checksum passed. The installer was not run. Live `VehicleWrite` 2/2 passed on isolated copies, including successful validation/save and conflict handling (UIA status, preserved draft, original vehicle data, newer setting, editor and return focus). Local evidence: `dotnet/artifacts/windows-ui/70ac033d6e7a463482cb2ec59806d415/windows-ui.trx`. |

Neither live run left a Vehimap process behind. These checks do not verify speech with a screen reader or imply that the entire extended UI suite was run on the new build.

## Fleet deadlines and storage load

The background notification path treated a nonempty timeline status as a deadline, including the price of a refuel or a history event. The same full timeline was constructed repeatedly for each vehicle in several fleet views. `BuildFleetDeadlines` now builds per-vehicle lists of inspection, insurance, reminder, document and active maintenance deadlines. It computes odometers across history and fuel once per call. The single-vehicle timeline still contains both kinds of activity. No projection is cached across edits. EN/CS tests check that prices alone are quiet and an expired policy counts once.

The advisor groups fuel entries once before running the existing analysis. Repair validation checks owner and unique history references in one pass through history. SQLite inserts reuse a prepared command within a single transaction, with fresh parameter values for each row. Neither the stale-write check nor rollback was bypassed.

Run `pwsh -NoProfile -File dotnet/build/Test-DotnetLargeFleet.ps1 -Vehicles 500` from the repository root, then repeat with `-Vehicles 2000`. Use `-NoBuild` only with current Release binaries. The ordinary suite and storage gate run the five-vehicle version. The synthetic fixture has 20 history and 50 fuel entries per vehicle, plus metadata, a document, a reminder, a maintenance plan and a repair. It checks row contents and order, edits at opposite ends of the dataset, SQLite backup export/import and restoration into a second temporary root. Five selections check the ownership of the displayed rows. No user databases, binary attachments or installed applications are used.

Reports under `dotnet/artifacts/fleet/` contain elapsed time and cumulative managed bytes allocated per phase, not retained heap size. The peak working set is for the **whole test host**, including multiple copies of the data used for assertions. Shell load starts at view-model construction and includes another load, not Avalonia rendering, native window startup or assistive technology latency. Timing is diagnostic, not a pass/fail threshold.

### Windows measurements, 21 December 2026

Single isolated Release runs, milliseconds except where indicated. Run-to-run load varied considerably. The 500-vehicle baseline predates all changes here; the 2,000-vehicle interim run already included deadline batching and SQLite command reuse, but not fuel/repair grouping.

| Vehicles / revision | Load | Guarded save | Export | Import | Restore | Shell load | Five switches | Host peak (MiB) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 500 baseline | 115 | 375 | 371 | 90 | 389 | 8,048 | 47 | 200.4 |
| 500 final | 310 | 1,135 | 673 | 252 | 734 | 2,507 | 130 | 196.0 |
| 2,000 interim | 1,618 | 2,579 | 2,055 | 963 | 2,733 | 20,713 | 375 | 481.1 |
| 2,000 final | 1,174 | 2,326 | 1,875 | 993 | 2,811 | 6,091 | 349 | 489.4 |

For 500 vehicles, cumulative shell allocations fell from 1,084 to 103 MB and guarded-save allocations from 126 to 64 MB. This is **not** a demonstrated improvement in save latency or peak working set. The largest final case restored 2,000 vehicles, 40,000 history rows and 100,000 fuel rows (14,610,432-byte database; 3,055,235-byte archive). Six seconds of synchronous shell construction is still material. Measure responsiveness on target hardware with rendered controls and screen readers before claiming large-fleet readiness.

Release verification: 908 unit, 123 compatibility and 37 UI configuration tests passed; the standard run skipped 72 opt-in scenarios. The storage gate independently reran 111 compatibility and 47 unit tests. Local Windows nightly `2.0.0-nightly.local.20261221094556` passed packaging, checksum, metadata and license checks without installing. Appium Windows `Startup` passed 1/1 against the local publish (vehicle-list focus, status and detail controls, clean exit). Local evidence: `dotnet/artifacts/windows-ui/705bcc33d6cb46a0aebcf4ae685ccfa7/windows-ui.trx`. This was not a large-fleet UI or speech test.

## Restore on a space-constrained NTFS volume, 21 December 2026

The original implementation left incomplete safety copies after pre-journal failures and leaked an additional attachment scratch directory after each interrupted rollback. Three local regression cases reproduced this before the fix. On a handled exception the writer now attempts to discard only the current unpublished copy or uninstalled scratch tree, never published evidence or another attempt's directory. SQLite online backup now maps SQLITE_FULL to the existing localized capacity message. Page-limit tests verify destination preservation, both languages and retry.

[Hosted Windows run 50776819530](https://github.com/vlcekapps/Vehimap/actions/runs/50776819530) passed all four ordinary restore scenarios at `d9003647` on a disposable 128 MiB NTFS VHDX. Staging and safety-copy failures left the live data intact. Replacement and cancellation during low space left recoverable evidence through two more failed loads. Each scenario verified original rows and attachment bytes after space was released, followed by successful replacement and verification of the incoming data. See [the repeatable protocol](RESTORE-RECOVERY.md#volume-capacity).

Local Release tests: 908 unit, 127 compatibility and 37 UI configuration tests passed; 72 live Appium scenarios were skipped. The storage gate reran 115 compatibility and 47 unit tests. Local Windows `2.0.0-nightly.local.20261221100725` passed packaging, metadata, checksum and published license checks. No installer was run.

## Emergency restore under disk pressure, 21 December 2026

Two regressions failed before the fix: repeated emergency replacement with an outstanding journal retained a full new staging copy, and a locked original attachment left a misleading empty safety directory. The desktop now checks the confirmed target before archive extraction, and storage checks for pending operations before staging. Failed installation keeps the recovery action only for the same verified target. A changed target or failed probe removes the outdated startup instruction and requests a restart.

[Hosted Windows run 50781394692](https://github.com/vlcekapps/Vehimap/actions/runs/50781394692) passed all seven capacity cases at `bcc2d9c7` on a disposable NTFS VHDX. In addition to ordinary restore it covered emergency attachment and SQLite staging and a failed auxiliary allocation after both replacements, before commit. All three verified the bytes of the unreadable database, WAL, SHM, rollback journal and managed attachment before freeing space and in the safety copy after retry. The incoming dataset and managed file were verified separately.

Release verification: 910 unit, 130 compatibility and 37 UI configuration tests passed. The UI project was rerun after adding the recovery scenario (73 opt-in live tests skipped without Appium). The storage gate passed 118 compatibility and 49 unit cases. Local Windows `2.0.0-nightly.local.20261221103352` passed installer packaging, checksum, metadata and published license checks. The installer was not executed.

The separate Appium Windows `Recovery` profile passed **2/2** on that local nightly. Normal startup reached the vehicle list. With a synthetic damaged database, UI Automation exposed the failed path and recovery advice, the matching localized emergency action was enabled and ordinary import was disabled. The original database and managed test file remained in place, no safety directory was created, and no Vehimap process remained. This checks discovery, not the picker, confirmation or spoken output.

## Confirmation and write-failure accessibility, 21 December 2026

The shared confirmation window previously described the affirmative action as focused even on emergency restore, where Cancel actually had focus. Ordinary restore, deletion and discard started on the destructive action. All now start on Cancel or Keep editing, with keyboard access to the read-only text. Ordinary restore now includes both paths like emergency restore. Headless Avalonia tests exercise Enter without navigation, Tab to the text, Escape, reverse navigation and deliberate confirmation for both restore modes and discard.

The new delayed disk-full tests initially failed in the repair editor: focus returned to the previous button rather than an input. Failure now requests the first field for the current repair action, without overriding field-specific validation. All seven editor cases check the accessible status, preserved draft, focus and a single successful retry after the failed write.

Appium Windows found a separate return-focus problem in the isolated detail window. On `2.0.0-nightly.local.20261221105706` the Recovery profile passed 2/3: Escape closed the dialog but the delete button did not regain focus (local evidence `dotnet/artifacts/windows-ui/9c13158019b44c32a5d8fbd80bf072df/windows-ui.trx`). The active workspace now handles focus after the asynchronous command releases the button. The same profile passed 3/3 on `2.0.0-nightly.local.20261221110044`, including unchanged SQLite vehicles after cancellation (`dotnet/artifacts/windows-ui/42ca8d3927eb43c6914c091bb1acf04e/windows-ui.trx`). Neither run chose a file in the native picker or measured speech.

On the same final nightly, live `VehicleWrite` passed 2/2 (local evidence `dotnet/artifacts/windows-ui/5de0f8c4356d41f28d8d2a2d389e8ef2/windows-ui.trx`). A concurrent change survived a rejected save, the UIA error and draft were present, and focus returned to the name field and then the initiating edit button after cancel. The second test verified invalid-date focus, corrected dates persisted in SQLite and keyboard navigation after saving. No test process remained.

Release verification: 921 unit, 130 compatibility and 37 UI configuration tests passed; the default run skipped 74 opt-in UI scenarios, of which the two live profiles exercised five separately. The storage gate passed 118 compatibility and 49 unit cases. Nightly packaging, installer checksum, metadata and published license checks passed. No installer was run. See the [manual follow-up](accessibility/manual-test-protocol.md#destructive-actions-and-failed-writes).

## Desktop contrast and reduced client area, 21 December 2026

The previous focus test treated translucent backgrounds as opaque and only read
XAML literals. Its replacement checks resolved foreground, surface and outline
brushes on live headless controls in light and dark variants, with high contrast
enabled and disabled. A source guard checks desktop views for fixed colors and
opacity. Notification placement tests include negative origins and scaling factors
of 1, 1.25, 2 and 4. The tray dialog test uses a long status and a 440 x 220 client.

The first live Windows `Shell` run on `2.0.0-nightly.local.20261221120900`
exposed an offscreen menu after initial vehicle-list focus: UIA showed the root
menu items at y = -211. The tray test timed out, teardown could not use the menu,
and isolation blocked the remaining four scenarios. Only that isolated test
process was stopped. Local evidence: `dotnet/artifacts/windows-ui/095485549acc4b9389f7b8c1a4fefd47/`.
The header now stays above the scrollable body. The keyboard regression exercises
1536 x 816, 960 x 500, 480 x 240, 1280 x 720 and 1400 x 920 logical client sizes
in a single session. It checks F10, forward/reverse Tab, menu visibility and
preserved vehicle selection after resizing.

On `2.0.0-nightly.local.20261221121343` the five live cases passed, but one
teardown retried after a category popup (`b5a02329cbf64db9bef9529c245f3844`).
A stronger assertion exposed that clicking a checkbox and then tabbing reached
Detail instead of the expected vehicle list (4/5, `7e3d6e7e0fcf42ef96ab81240512c607`).
The checkbox had a UIA identifier but lacked the XAML name used to install
its navigation handler. Both UI suites now start from verified list focus and
exercise the filter and tab boundaries by keyboard without toggling a filter
or opening a popup. The headless test also checks the named control.

On `2.0.0-nightly.local.20261221122245`, the first reverse Tab from the
vehicle list timed out once during a concurrent suite run (4/5,
`36a50b47b7474dcd8eed5dd63f58bb47`). UIA still showed list focus. The same
keyboard test passed in isolation and the complete `Shell` repeat passed 5/5
with no test process left (`dotnet/artifacts/windows-ui/7990677cfe0646c5ad031eb5390a672d/windows-ui.trx`).
The timeout cause is not established; recheck first-key behavior under load
with [NVDA and Narrator](accessibility/manual-test-protocol.md#desktop-contrast-and-scaling).

Release tests: 929 unit, 130 compatibility and 37 UI configuration cases passed;
74 live tests are opt-in. The storage gate passed 118 compatibility and 49 unit
cases. Nightly packaging, installer metadata, checksum and published license
checks passed. The installer was not run. These are not measurements of actual
Windows contrast themes, 200/400% display scaling or screen-reader speech.

## Modal forms and early keyboard navigation, 21 December 2026

Seven modal editors, Settings and maintenance completion now adapt to the
monitor working area. Field groups stack without recreating controls. Long
status messages can be scrolled by keyboard, while short messages do not add
a Tab stop. Settings reports the first invalid field for both save and backup.
The maintenance completion error is separate from scrollable plan details.

An intermittent headless F10 failure led to a focused reproduction: 160 ms
after opening, the delayed vehicle-list request displaced focus from File.
The window now observes focus on the bubble route and checks actual focus,
visibility and activation before deferred work. This does not establish the
cause of the earlier independent WinAppDriver first-key timeout.

The regression suite exercises eleven form scenarios and two startup paths,
including draft preservation, keyboard scrolling and early input.
Check actual display and text scale and speech separately using the
[manual protocol](accessibility/manual-test-protocol.md#desktop-contrast-and-scaling).

Release tests: 942 unit, 130 compatibility and 37 UI configuration cases passed.
74 live tests are opt-in. The storage gate passed 118 compatibility and 49 unit
cases. Nightly packaging, installer metadata, checksum and published license
checks passed for `2.0.0-nightly.local.20261221130454`. No installer was run.
Live Windows results below use disposable copies of this build. The local
evidence paths are relative to `dotnet/artifacts/windows-ui/`.

- `Settings`: 4/4, `ad7a95f97e2943c4af8a820feef6fe8c/windows-ui.trx`.
  The Save button and Ctrl+S both returned focus to the invalid inspection
  reminder. The dashboard preference and immediate backup were also checked.
- `Shell` first passed 4/5 (`aee9d100fd494866b22b2e0b2b39b717/windows-ui.trx`).
  The first Shift+Tab timed out with UIA reporting vehicle-list focus. That
  snapshot does not identify which process received the keystroke. The test
  now waits for the foreground window to belong to the app process reported
  by UIA before sending the first chord. It never forces activation, retries
  a missed chord or changes the expected target. The isolated test passed.
- The repeat still timed out on the first Shift+Tab despite the foreground
  check (4/5, `ef716574f1c34a6b9f315e37a513d10d/windows-ui.trx`). A separate
  deterministic headless reproduction failed from the focused list **row**,
  even though the same test from the list control passed. The existing list
  Tab handler now sends a plain Shift+Tab directly to the last filter from
  either starting point. The test exercises both paths at five window sizes.

After the row fix, the same Release suite passed again. The new Windows
package `2.0.0-nightly.local.20261221132121` passed readiness and license checks.

- `VehicleWrite`: 2/2, `94d3a43d877a41d6b8ce15b28eeb02b2/windows-ui.trx`.
- `Settings`: 4/4, `390ab6794eb14d9ca92a59822cc911ff/windows-ui.trx`.
- `Shell` still missed the first chord (4/5, `b9c0b293937b4b8894346043eee60164`
  and `3eb4f5b09d0e43748fb783bd9202a185` with ten-second launch wait). The
  app fix addresses a proven row-navigation bug, not all driver timeouts.
  An isolated direct run passed, but running just that case via the script
  also timed out (`d81ea89dbf4747e8bafd44b12af58e20/first-key.trx`). A native
  driver experiment failed before sending keys and was not retained.
- Direct `dotnet test --environment` passed the same five shell cases together
  (`direct-shell-132121/windows-ui.trx`). The script now scopes settings to
  the test host and reports individual scenarios. Do not treat a successful
  run as proof of the timeout's cause. Verify first-key response manually
  before beta, including Shift+Tab immediately after startup with NVDA.
- The final scripted `Shell` run passed 5/5
  (`d97f8ecbea474501b298205dfc9cb63d/windows-ui.trx`) at the default five-second
  launch wait. No Vehimap process remained after the three successful profiles.

## Update checks and cancellation (2026-12-23)

- Manual links previously went to the OS without the installer's URL checks.
  Reject unsafe links, duplicate fields and unknown channels. Only an absent
  channel selects the original stable default. GitHub links must match the
  configured project, channel tag and platform package before opening or
  downloading. Test all twelve channel/platform manifests. Size and SHA-256
  from the same manifest are integrity checks, not independent code signing.
- Bound manifest input (64 KiB, 25 seconds for network reads), package size
  (512 MiB) and inactive download reads. The legacy ZIP path now uses
  `SafeDataArchive`. Recheck eligibility before download and keep pending
  edits intact. Do not start a second concurrent check.
- Previously the title-bar close could leave work running, repeated Escape
  could close early, and cancellation appeared as a failed check. The window
  now waits for preparation to finish, ignores late progress and discards a
  late ready plan. A failed transfer no longer forces the meter to 100%.
  Failure to launch also requests best-effort cleanup of owned staging files.
- `UpdateSafetyTests.cs`, `DesktopAppShellControllerTests.cs` and
  `DesktopUpdateDialogTests.cs` cover the boundaries, editor interlock,
  cancellation race, layout and keyboard access. The first solution run
  identified a stale fixed-size exception for the progress window. Both
  update windows must now explicitly support resizing.
- In-place upgrades rewrote the language seed even when the wizard reused
  its previous language without asking. Snapshot channel registration in
  `InitializeSetup` and write the seed only on fresh installs. Check the
  compiled installer in a disposable Windows account before beta: install in
  Czech, change the app language to English or System, then upgrade. Verify
  the preference, desktop shortcut and startup after relaunch. A template
  test and successful compilation are not a live upgrade test.

Release tests passed: 969 unit, 130 compatibility, 37 UI configuration;
74 live scenarios skipped by default. Storage gate: 118 compatibility and
49 unit cases. Windows `2.0.0-nightly.local.20261223130720` passed packaging,
installer checksum, metadata and publish license checks. Live Appium Windows
tests on isolated copies, under `dotnet/artifacts/windows-ui/`:

- Startup 1/1: `faddb1e38ff74f9799eb7ae631f59d89/windows-ui.trx`.
- Dialogs 1/1: `5dbcec1640d54b809dbe54fe76419368/windows-ui.trx`.
  Settings, About, update result focus and Escape back to the vehicle list.
  The test does not activate the install action or validate speech.
  Cancellable transfers were tested with controlled inputs, not a live release.

## Document actions and destructive operations (2026-12-23)

- **P1, data loss:** History, Fuel, Reminders, Maintenance and Documents could
  delete the selection immediately, including the last managed attachment.
  Require a positive response in the active owner's confirmation window.
  Include the vehicle, selected entry and any managed copy consequence. Decline
  without an owner/handler or after a data, vehicle or entry selection change.
  Vehicle deletion uses the same post-confirmation identity check.
- **P1, file handling:** Loading a record could probe a UNC path during audit,
  and direct opening trusted a cached existence flag and an arbitrary file
  association. Share the read-side path policy across projections, audit,
  search, editor and service book. Recheck before launch, limit direct opening
  to document/image extensions and keep folder access for other local files.
  See [import safety](IMPORT-SAFETY.md) for boundaries and limitations.
- **P2, editor consistency:** Clearing an external path previously restored it
  on save. Now only the reference is cleared. A blank managed replacement
  retains the copy; changing attachment mode without a valid replacement cannot
  silently discard the old reference. The picker belongs to the active dialog;
  cancelled, failed or late results cannot replace a different draft. Managed
  copy uses the archive's single-file size limit.
- **Regression coverage:** `EntryDeleteSafetyTests.cs`, `ConfirmationDialogTests.cs`
  and `MainWindowViewModelNavigationTests.cs` exercise consent, selection,
  rollback, stale file paths, reserved names, extension handling, picker
  lifecycle, size limits and focus. The Windows Repairs profile checks the
  actual selected history row, not just its list container, plus the persisted
  history after Escape. This is not a manual speech or installed-upgrade test.
- **Test reliability:** WinAppDriver pointer clicks during startup sometimes
  left Detail selected or moved focus to a filter. The scenario waits for
  foreground and initial list focus. It uses F10 and arrows for the vehicle
  menu, Tab and arrows for the History card, and mouse clicks for opening the
  separate workspace. Window lookup timeouts capture UIA evidence only for
  isolated sessions. Recheck pointer behavior on real desktops before beta;
  keyboard success alone does not establish a pointer fix.
- **Windows verification:** Release solution tests: 998 unit, 130 compatibility
  and 37 UI checks passed, 74 opt-in UI cases skipped by default. Storage gate:
  118 compatibility and 49 unit checks passed. Nightly readiness and publish
  license checks passed. Against `2.0.0-nightly.local.20261223134548` the final
  isolated Appium Windows runs passed Repairs 3/3 and Recovery 3/3 with no
  residual application process. No real user database or installed copy was used.

## Period costs, ordering and maintenance completion (2026-12-23)

- **Data integrity:** A price or quantity containing stray characters could turn into a different number. Check grouping and currency boundaries rather than dropping everything but digits. Keep legacy amounts such as `2 500,-` and `1,234.50 USD`. Invalid samples remain available for correction; fuel warnings identify the entry. A missing purchase cost makes the full-tank segment cost and rates unknown, not its measurable consumption. Fleet costs no longer use a partial distance denominator. A recorded zero is distinct from a missing cost. Totals remain totals of recorded numeric values, not estimates of omitted purchases.
- **Presentation:** History and recent history now share one projection. Sort typed dates and numeric values, not the current culture's rendering of units, validity prefixes, thousands separators or rounded miles/gallons. Document rows include the price in the desktop and mobile accessible label. An initial full run caught a missing mobile formatting argument; the mobile regression now checks the amount and excludes internal attachment paths.
- **Dialog safety:** Only the active host handles shared completion/template events. Closing a workspace window releases the data context. Disabling history skips its fields and validation without clearing a draft on re-enable. Earlier odometer samples cannot extend the plan's distance interval or replace a higher service reading on the next completion. No automatic rewriting of stored readings, schema change or new keyboard handlers.
- **Regression coverage:** `LegacyCostAnalysisServiceTests`, `LegacyFuelAnalysisServiceTests`, `DesktopProjectionAndNavigationServiceTests`, `MobilePlatformFoundationTests`, `MainWindowViewModelEditingTests` and the Windows `Maintenance` profile. The corrected Release run passed 1,021 unit, 130 compatibility and 37 UI configuration tests; 74 opt-in UI scenarios were skipped by default. Storage gate: 118 compatibility and 49 unit tests.

Windows nightly `2.0.0-nightly.local.20261223154006` passed installer checksum,
metadata and published-license checks. Isolated Appium Windows runs passed
without a leftover Vehimap process. Local evidence under `dotnet/artifacts/windows-ui/`:

- Maintenance 1/1: `170bf34e47e04e548b591323291fb4d7/windows-ui.trx`. Date focus, odometer name with unit, history off/on, Tab and Shift+Tab, Escape to the original action. Persistence is covered separately by view-model tests.
- Startup 1/1: `bc97f99622784b3c94d068c12fa94484/windows-ui.trx`. Vehicle list focus and startup controls. Neither run measures spoken feedback.

## Deadline, notification and calendar follow-up (23 December 2026)

- **Maintenance:** active plans without a calculable service date were missing from attention checks once a reading existed. The audit now carries their distance status and plan ID to the advisor, vehicle summary and notification target. Use the same highest usable reading, service baseline and configured threshold as the timeline. A plan with a date still uses its real calendar deadline, even when its distance is already exceeded. No invented calendar date or duplicate mileage warning for such plans.
- **Consistency:** inspection and insurance fallback thresholds now use the same settings snapshot as the dialog. Due priority is data, not a translated phrase. An expired document is no longer hidden by an upcoming one in vehicle summaries, filtering, search or print. Non-default vehicle states are localized in the accessible summary.
- **Notification activation:** the same audit selection excludes planned repairs both when announcing and when opening the item. The regression uses a silent repair sorted before a due service, verifies the selected plan and checks the requested list focus. The day key uses the actual date, not localized display text. This does not turn the notification into a permanent link to an earlier data snapshot.
- **Calendar:** verify translated titles without changing identity, different imported IDs, Gregorian leap day under a Thai system calendar, selected units, and a single escaped copy of multiline notes. This covers the generated file, not synchronization or de-duplication by third-party calendar clients.
- **Regression evidence:** Release solution passed 1,032 unit, 130 legacy compatibility and 37 UI configuration tests. The default run skipped 74 opt-in UI tests. The separate SQLite gate passed 118 compatibility and 49 unit cases. Tests include `LegacyAuditServiceTests`, `LegacyTimelineServiceTests`, `LegacyCalendarExportServiceTests`, `DesktopProjectionAndNavigationServiceTests` and `MainWindowViewModelVehicleListAndQuickActionsTests`. No schema change. Speech and native notification activation still need manual verification with assistive technology.

The Windows nightly `2.0.0-nightly.local.20261223160114` passed installer checksum,
metadata and published-license checks. Isolated Appium Windows runs passed
without a leftover Vehimap process. Local evidence under `dotnet/artifacts/windows-ui/`:

- Shell 5/5: `a2def272c1444973a298df88da91a44a/windows-ui.trx`. Startup, F10, ordinary tab order, workspace headers and accessible tray actions.
- Maintenance 1/1: `2025c2fecc364651a7c864d6365951c1/windows-ui.trx`. Completion dialog fields, history toggle, keyboard traversal and focus return. Neither run measures spoken feedback.

## Nightly source traceability (23 December 2026)

The rolling release replaced its assets but retained an annotated tag pointing
to the 1.0.2 source. The release job now moves only the rolling nightly ref,
with a lease on its previous value, to the tested workflow SHA. Nightly runs
are serialized through the manifest update. Versioned promotion releases may
not be deleted and recreated by that job. Compare the remote nightly tag with
the build SHA rather than the later manifest commit; see [RELEASE.md](../../RELEASE.md).
The first scheduled or manual run containing this workflow change still needs
end-to-end observation. The December 23 manual build started before this fix.

## Backup and restore review (23 December 2026)

- **Data integrity:** archive staging previously stripped a second `data/` path segment after removing `attachments/`. Backup and vehicle package export now share one copy routine rooted at the archive. Round trips verify distinct contents for two documents with the same basename. Invalid managed references cannot enter an ordinary restore even if the corresponding archive file is absent.
- **Restore decision:** a normal restore reviews the loaded bundle once, counts missing managed files, and requires separate consent before proceeding without them. The unreadable-database branch still refuses incomplete backups. A stale desktop snapshot is rejected under the SQLite lease before replacing live files. After a successful commit, an interrupted health check reports a separate warning. See [RESTORE-RECOVERY.md](RESTORE-RECOVERY.md) for what the check does not cover.
- **Backup retention:** the old wildcard could delete unrelated backups even on a timer tick. Prune only reserved automatic names after a complete export and metadata save. Refuse linked destinations and ignore foreign migration and automatic-backup paths in restored settings. Incomplete backups can exceed the configured retention limit.
- **Accessibility and language:** the incomplete-backup warning uses the existing modal with initial Cancel focus, a selectable message, and a distinct confirm action. Headless checks cover Enter, Escape, Tab and Shift+Tab. Restore tests switch languages both ways, check the warning and identify the restart requirement. The health report now checks individual managed paths rather than only the directory.
- **Release tests:** 1,049 unit, 138 compatibility and 37 UI configuration tests passed; the default run skipped 74 opt-in UI scenarios. No schema or archive format change.

The SQLite gate passed 126 compatibility and 67 unit cases. Windows nightly
`2.0.0-nightly.local.20261223170207` passed packaging, installer checksum,
metadata and published-license checks. The isolated Windows Appium Recovery
profile passed 3/3: startup, unreadable database and canceling a vehicle
deletion. No Vehimap process remained. Local evidence:
`dotnet/artifacts/windows-ui/9accad06601248e59300f0f9a9f006b9/windows-ui.trx`.
The native picker, spoken output and actual installer execution were not tested.

## Desktop exports and service book (27 December 2026)

- Check the final file name and extension for HTML/HTM, TSV, ICS, backups and vehicle packages. A picker filter alone is insufficient. Recheck HTML before handing it to the OS. Report a saved file separately from a failed browser launch.
- Stage in the destination directory, close the writer and validate archives before replacement. Reject existing read-only files and file links. Compare existence, size and last-write time to detect changes during preparation. This is not a lock: a same-size change with an unchanged timestamp or a change between the last check and replacement can go undetected. Power loss and network filesystem semantics are not covered.
- Cost TSV keeps potential formulas as literal text. The cost and service book reports expose attachment names, not directory paths. This does **not** anonymize vehicle data, notes or file names. History and fuel dates follow display settings; a document month does not acquire an invented day.
- Printed fleet totals include vehicles with blank or padded categories. HTML tables have localized names and scoped column headers. In the service book, moving between lists with Tab or Shift+Tab updates the shared detail and Open action; an empty book focuses Export.

Regression coverage: `ExportFileSafetyTests` (also in the storage nightly gate),
`DesktopAppShellControllerTests`, the cost, fleet and service book report tests,
and `ServiceBookWindowViewModelTests` with headless Avalonia keyboard input.
Windows Release verification: 1,081 unit, 138 compatibility and 37 UI tests
passed. The storage gate reran 126 compatibility and 81 unit cases successfully.
74 opt-in UI cases were skipped; no live Appium server was available.

Before beta, check the native overwrite prompt and focus return from file dialogs
in both shell and modal windows. Verify speech for the selected item, failed save
and saved-but-not-opened status with NVDA and Narrator, and read the generated
tables in a browser. These checks are distinct from the automated tests.

## Desktop startup and background work

- **Activation:** the single-instance pipe is restricted to the current user.
  A pending activation waits for window initialization. An activation callback
  failure must not stop the next launch from reaching the current instance.
  The desktop chooses visible vs. hidden startup before showing the window,
  not during a later refresh. A detected tray failure restores the shell.
- **Autostart:** each channel has a distinct entry, including the macOS agent
  label. Check the command before claiming a shared legacy entry. Never
  overwrite another target. Exercise enable/disable in a temporary directory,
  including the same executable with different arguments and a legacy entry.
- **Background work:** coalesce refresh requests. Skip stale data after a
  failed load, retain daily alert suppression only after successful presentation,
  and distinguish a completed archive from a failed settings write. Do not
  prune previous archives on that failure.
- **Backup consistency:** export the database and enumerate managed attachment
  references from the same detached snapshot. A regression clears the live
  records after writing the temporary database, then reopens the archive and
  checks the original documents, three included files and one missing file.
- **Manual acceptance:** using a disposable Windows profile, launch hidden,
  immediately reopen, and check focus after the delayed refresh. Repeat with
  a nested editor and a maximized shell. Check tray exit before the first
  visible window, sleep/resume, sign-in with two channels and screen-reader
  delivery of both native and fallback alerts. Native Linux tray availability
  and macOS login behavior need their own desktop sessions.

### Windows verification, 27 December 2026

Release tests: 1,092 unit, 139 compatibility and 37 UI configuration tests
passed; 74 opt-in UI cases skipped in that run. Storage gate: 127 compatibility
and 82 targeted unit cases passed. Local win-x64 Nightly
`2.0.0-nightly.local.20261227100333` passed packaging, checksum, metadata
and license checks. The installer was not run.

The initial Appium probe preceded server readiness and ran no scenarios.
After waiting for a ready response, the isolated live Shell profile passed 5/5:
visible startup controls, F10, ordinary tab order, workspace headings and
accessible tray actions. No Vehimap process remained. Local evidence:
`dotnet/artifacts/windows-ui/3cc279f1917a47c3aca43dfb323eff9b/windows-ui.trx`.

## 27 December 2026: restore outcomes and attachment rollback

Ordinary restore now distinguishes a failure before replacement, an unfinished
rollback, pending cleanup after commit and a session that needs reloading after
commit. Until a successful reload the latter three block further imports and
hide stale workspace content. An incomplete committed journal cannot silently
create a new empty database. A matching original attachment tree can be reused
without consuming the independent safety snapshot. See [the restore protocol](RESTORE-RECOVERY.md).

The first compatibility run caught a test expecting an I/O failure rather than
the invalid-data error for a missing safety file. The corrected test checks
that the journal survives the rejected write and the original rows and bytes
return once the file is available. The repeated Release suite passed 1,099 unit,
146 compatibility and 37 UI tests; 74 opt-in UI cases were skipped. The storage
gate passed 134 compatibility and 91 focused unit cases. The local Windows
nightly `2.0.0-nightly.local.20261227104419` passed packaging, metadata,
checksum and license checks. The installer was not run.

The isolated Appium Recovery profile passed 3/3: startup controls, failed
database location with ordinary import blocked, and cancelling vehicle deletion
with return to detail. No Vehimap process remained. Local evidence:
`dotnet/artifacts/windows-ui/a8671e1614f84410b53f10efac85267b/windows-ui.trx`.
Notice focus and keyboard navigation were tested headlessly, not with a screen
reader. Verify [spoken recovery messages](ACCESSIBILITY.md#restore-notices)
with NVDA and Narrator before beta.

[Hosted Windows run 52097458945](https://github.com/vlcekapps/Vehimap/actions/runs/52097458945)
passed all eight capacity scenarios at `c91ab679` on a disposable NTFS volume:
five ordinary and three emergency restores. The verified original attachment
tree was restored before space was freed after replacement failure and after
cancellation. With the original tree unavailable, two failed reloads preserved
the safety copy and journal until space was freed. All eight retries succeeded.

## 27 December 2026: cross-workspace selection and editor focus

Direct navigation must not substitute a different vehicle or the first row
when a specific record has disappeared. Check the owning vehicle, entity kind
and record ID before changing selection. Keep the requested target across a
discard prompt. When the destination exists but is filtered out, relax only
the blocking filters and select the visible row. Do not write vehicle filter
preferences just to reveal an item. Ordinary list refresh and returning from
a resolved audit issue may select another visible row without opening it.

The dashboard uses the last focused list for shared vehicle actions. A
selection in the full audit outside the dashboard's eight visible issues
does not authorize an action in the shorter list. Multiple warnings for one
record are distinguished by category and title within the current session.
Searching for a vehicle no longer resets fleet deadlines, the current tab
or keyboard focus when there are no matches.

Release tests: 1,112 unit, 146 compatibility and 37 UI configuration tests
passed; 74 opt-in UI scenarios were skipped by that command. The storage
gate passed 134 compatibility and 91 focused unit cases. Avalonia Headless
exercised F2 with different vehicles selected in each list, Escape, Ctrl+S,
Ctrl+H, Ctrl+R, the accessible edit name and an empty search. The local
Windows build `2.0.0-nightly.local.20261227112825` passed packaging, metadata,
checksum and license checks without installing the package.

The separate Windows Appium Core run passed 6/6 on isolated copies: startup,
F10, vehicle save and cancel focus, text cursor navigation and opening a combo
box with the arrow key. No Vehimap process remained. Local evidence:
`dotnet/artifacts/windows-ui/904046de516a4e1e872440eaae77ee48/windows-ui.trx`.
This is not a live screen-reader test of dashboard navigation. Use the
[manual focus checks](ACCESSIBILITY.md#vehicle-identity-and-focus-across-lists)
with NVDA and Narrator before beta.

## Deletion, attachment references and delayed writes

- The previous confirmation omitted faults that would be deleted with a vehicle. Both languages now include open and closed faults and identify the vehicle by name, make/model and plate. Check the owner before and after confirmation, not just the entry ID. Template previews keep the originating vehicle ID; completing maintenance checks the plan shown in the dialog.
- A reference check against only the in-memory fleet could miss a newly linked attachment. The SQLite cleanup path now takes the storage lease, reserves the SQLite writer slot and compares the committed document snapshot with both the session and database before unlinking. A conflict skips cleanup. The database commit and file removal remain separate: a file may be left behind. This does not protect against a separate program changing the files themselves.
- Evidence and settings writes share a non-blocking session guard. A failed preference, notification or backup metadata write restores only the original settings, not a stale fleet. Queued preferences are tied to the session dataset that requested them.
- Regression coverage: `DeletionSafety_`, `EntryDelete_`, `MutationSafety_` and `SQLite_attachment_cleanup_`. See the [keyboard and speech checks](ACCESSIBILITY.md#vehicle-identity-and-focus-across-lists) for manual acceptance.

Verification on Windows, local `2.0.0-nightly.local.20261227170617`: Release
passed 1,123 unit, 147 compatibility and 37 UI configuration tests. Of 74
opt-in UI cases skipped by the solution run, the separate Windows Appium
Recovery profile passed 3/3 on isolated copies: startup, emergency restore
and cancelling vehicle deletion. The latter checked initial Cancel focus,
Tab to the message, Escape back to Delete and unchanged persisted vehicles.
Local results: `dotnet/artifacts/windows-ui/7f8a97aad2f84014ad7e6b23e666b113/windows-ui.trx`.
The storage subset (135 compatibility and 109 unit cases), local package
readiness and license checks passed. No installation or screen reader
speech validation was performed in this pass.

## Reload and emergency recovery

- The previous refresh path could resolve a different data folder or initialize an empty database. [Existing-only reload](RESTORE-RECOVERY.md#reload-without-initialization) keeps the location fixed. Tests temporarily move the database or the whole test directory, change the locator, verify that neither path is initialized, and check selection and tab after a manual retry.
- The emergency path did not report deferred cleanup and could lose the distinction between an interrupted rollback and a retryable failure. Tests interrupt rollback with an unavailable original, verify the journal survives, then return the original and resume recovery. Separate cases cover each orphaned SQLite sidecar.
- Windows local build `2.0.0-nightly.local.20261227173128`: 1,128 unit, 151 compatibility and 37 UI configuration tests passed. The storage subset passed 139 compatibility and 114 unit cases. Package readiness and license checks passed without installation.
- Of the 74 opt-in UI cases skipped by the solution run, the separate Windows Appium Recovery profile passed 3/3. It checked startup, canceling deletion, and the damaged database flow including the new error details dialog, Tab, Escape and focus return. Local evidence: `dotnet/artifacts/windows-ui/62c94cda30c84cc3a827c4362406b199/windows-ui.trx`. The [speech and copy checks](ACCESSIBILITY.md#reading-a-loading-error) remain manual.

## Modal ownership and update handoff

- Closing an owner could discard an editor's draft before Avalonia knew whether the parent would actually close. All seven editor cases reproduced the failure. An owner-close request now leaves the form open; cancellation runs on actual close. Tests then save the same draft with Ctrl+S. Separate tests veto an editor close and retry Escape, and cover Settings, maintenance completion and the starter bundle.
- The manifest request previously left the shell interactive until the result arrived. A delayed result could compete with a new dialog. The check now runs inside the result window. Cancel, Escape, title-bar close and caller cancellation abandon the request; a late response cannot reopen the window or update shell status. The result focuses Copy details rather than a download or installer action.
- After download, recheck the owner, other modal windows, pending edits and writes before handoff. Discard a ready plan if the window was hidden or another dialog appeared. An update-triggered exit on the UI thread no longer posts another dispatcher turn. Tests use an inert launcher, not a live upgrade.

Windows verification, local build `2.0.0-nightly.local.20261227190935`:

- Release solution: 1,148 unit, 151 compatibility and 37 UI configuration tests passed. The storage subset passed 139 compatibility and 114 unit cases. Package metadata, installer checksum and published license checks passed. No installer was run.
- The solution skipped 74 opt-in UI scenarios. Separate Windows Appium runs passed Dialogs 1/1 and Core 6/6 on isolated copies, including Copy details focus, Escape back to the list, F10, editing, saving, cancelling and startup. Neither run left a Vehimap process behind. Local TRX files under `dotnet/artifacts/windows-ui/`: `5a93fa7449874756b71758811472eae2/windows-ui.trx` and `28788b50155a4f3eb8cfc006a2212539/windows-ui.trx`. Delayed responses and owner close races were exercised in headless tests; [speech and taskbar interaction](ACCESSIBILITY.md#update-checks-and-unsaved-forms) remain manual.

## 28 December 2026: document attachment replacement

- Switching to an external path previously suggested the existing managed file. It still opened locally, but the document no longer contributed that file to backups. The editor now requires a new external link to point to an existing local file outside managed storage. Older links can still be edited without rewriting the path. A SQLite backup round trip checks the original file bytes after a rejected switch.
- Replacing a managed file now requires a decision inside the document editor. The path and attachment mode invalidate a delayed picker result. Cancellation, a changed source or a missing confirmation owner preserve the draft and original copy. If the external file disappears during the database commit, the link is saved, the old copy is retained on disk and the user is warned to check the link before backup. This is not an automatic recovery or a guarantee about external storage.
- The attachment mode no longer depends on a translated label. Managed import rejects Vehimap database and journal names, backup and vehicle package extensions to avoid accidental redistribution. This is a name check, not content inspection. Path checks include symbolic links; verify native Unix path handling separately.
- For the real Windows UI use the isolated `Documents` profile. The [manual protocol](accessibility/manual-test-protocol.md) covers the speech checks that automation cannot establish.

Windows verification, local `2.0.0-nightly.local.20261228100909`: 1,165 unit, 151 compatibility and 37 UI configuration tests passed. The solution skipped 74 opt-in UI cases. The separate storage gate passed 139 compatibility and 133 unit cases (overlap with the solution); MSBuild retried a copy while the first test host was finishing. The published license, installer checksum and metadata checks passed without installing the package. Live Appium Documents passed 1/1 on this build, including validation, Escape, Ctrl+S, confirmation, SQLite and file contents. No test app remained running. Local evidence: `dotnet/artifacts/windows-ui/ecfe53108cd04caca8275efe4b138fd4/windows-ui.trx`. NVDA, Narrator and native macOS/Linux runs are not covered by this result.

## 28 December 2026: pending repairs and linked history

- Completing a repair now identifies the original fault and lets the user inspect the selected work, including notes, before linking it. The preview is read-only. Switching back to a new history entry preserves the draft. The completed row uses the actual work date; the detail also retains the planned date and rescheduling reasons.
- An equivalent date written differently is not a reschedule. Submitting an unchanged date in the reschedule dialog, or leaving a reason after reverting a date change in Edit, returns focus to the date instead of silently losing the reason.
- Editing the linked history entry cannot move completion before discovery. Its description and the repair resolution are saved together and rolled back together on write failure. No existing records are rewritten on load. A refresh failure after a successful commit is a warning, not a reason to submit the same repair again. Delayed audit navigation and save check vehicle ownership again.
- The first Windows UI run stopped at the initial focus check in both scenarios: the UIA snapshots showed the selected vehicle row with keyboard focus but no automation ID. The test now checks the foreground process and accepts either the populated vehicle list or its selected row, without activating the window or sending a corrective click.

Windows verification, local `2.0.0-nightly.local.20261228103156`: 1,174 unit, 151 compatibility and 37 UI configuration tests passed; the solution skipped 74 opt-in UI cases. The storage gate repeated 139 compatibility and 154 unit cases. The published license, installer checksum and metadata checks passed without installation. After the test-only focus correction, the 37 UI configuration tests passed again and live Appium `PendingRepairs` passed 2/2 from vehicle detail and menu (local evidence: `dotnet/artifacts/windows-ui/9954ec7493974d468af677a92a79616b/windows-ui.trx`). These live cases create new work. Linking existing work is covered by SQLite and headless dialog tests; [manual speech checks](accessibility/manual-test-protocol.md) with NVDA and Narrator and native non-Windows testing remain pending.

## 28 December 2026: maintenance completion and dashboard return

- Both desktop entry points previously dismissed the completion form before the database accepted the changes. The shared editor lifecycle now waits for the plan and optional history entry to commit together. Slow writes block duplicate submission and closing. A failed write restores the previous baseline and leaves the draft in the dialog; a refresh failure after commit is reported as a warning, not a failed save.
- Compare the service date and canonical odometer against **this plan's** previous service, not later trips or fuel purchases. Equal values are valid. Replaying a submitted dialog result is not valid, even if the replacement plan has identical values. Correct baseline errors in the plan editor. No schema change or automatic rewriting of existing plans.
- The cost field identifies the currency, and the date field's help identifies the vehicle and service. The dashboard returns to the deadline by vehicle, kind and plan ID rather than row number, or to the remaining list if the deadline leaves the top ten.
- The first Windows run did not establish pointer focus on a row in the scrolling dashboard or on the note field. The repeat used keyboard traversal, checked the actual focused field before pasting and read the value back. This verifies keyboard use, not pointer hit testing at all scroll positions. The [manual protocol](accessibility/manual-test-protocol.md) still requires NVDA and Narrator checks.

Windows verification, local `2.0.0-nightly.local.20261228105830`: 1,182 unit, 151 compatibility and 37 UI configuration tests passed. The solution skipped 74 opt-in UI cases. The SQLite gate repeated 139 compatibility and 166 unit cases. The published license, installer checksum and metadata checks passed without installation. Live Appium `Maintenance` passed 2/2 (local evidence: `dotnet/artifacts/windows-ui/28a348f95ad5452ca15d0db92bfda41c/windows-ui.trx`). The live run covered cancellation from the dashboard, keyboard navigation, validation and a real isolated SQLite save from Maintenance. Dashboard reordering after save, simulated write failure and retry were tested in headless Avalonia.

## 28 December 2026: vehicle bundle and recommended maintenance templates

- The post-create offer, vehicle menu, detail and recommended templates closed an editable dialog before persistence. They now use one editor lifecycle and recheck the owner, data root and selected vehicle. A delayed write blocks edits, closing and duplicate submission. A failed write restores the previous data and preserves the draft. A committed write followed by a failed screen refresh is not resubmitted.
- Validate all checked items before mutation. Document price and validity use the same rules as the document editor. The localized reminder date is stored as ISO and the distance interval as whole kilometers. A template does not invent a last service date or odometer reading. Preview and submission use the same structured keys, including catalog aliases and custom values containing delimiters. A collision stops the entire submission and focuses the conflicting title.
- The list and form stack at narrow widths. A headless regression at 360 × 400 reproduced a scrolled-away error in both modes. A new error now scrolls the message pane back to the beginning without moving keyboard focus away from the invalid field. Bulk selection publishes a single summary update.
- Live Windows Appium `Bundle` passed 2/2 on local `2.0.0-nightly.local.20261228113338` (local evidence: `dotnet/artifacts/windows-ui/2994ae8c785f447283c605003641bca5/windows-ui.trx`). It checked menu cancellation and return to the vehicle list, then keyboard selection, rejected months, correction, one SQLite insert and return to the maintenance list. No test app remained running. Subsequent wording, summary batching and error scrolling changes are covered separately by automated tests, not by this live run.

- At 360 × 400 the longer heading in the maintenance-only variant could also collapse the list to zero height. The compact layout now hides the redundant visible heading, keeps the list's accessible name and tests for a usable viewport.
- Windows verification, final local `2.0.0-nightly.local.20261228114353`: 1,187 unit, 151 compatibility and 37 UI configuration tests passed. 74 opt-in UI cases were skipped in the solution run. The separate SQLite gate passed 139 compatibility and 186 unit cases (overlap with the solution). The published license, installer checksum and metadata checks passed without installation. NVDA/Narrator speech and real scaling remain manual acceptance work.

## 28 December 2026: workspace traversal, reminder dates and UI test isolation

- A manual Shift+Tab handler sent focus from a populated history list to the tab header instead of the adjacent sort checkbox. Removed that handler on 13 cards, including their separate windows. Headless Avalonia exercises real Tab and Shift+Tab events, including the independent reminders window. Keep the vehicle-list boundary separate.
- Event input no longer infers a missing day or year. The reminder list, detail and mobile list agree with timeline eligibility. The original incomplete value remains editable. A repeat command cannot advance the saved date behind a draft. The missing-insurance shortcut no longer compares translated titles.
- The previous Windows tests could attach to another window after launch failure. Both drivers now require a new portable copy and an executable-path match. Source data and update directories are excluded before recursion. Keyboard input and clipboard writes wait for the verified process in the foreground. Test data is synthetic; closing the driver is not proof of process exit.
- Some older smoke cases searched an empty vehicle, used obsolete automation IDs, assumed a particular current alert despite tied dates, or tried to type directly into a selector. The new `Workspace` profile verifies the intended selection before use, exercises cancellation and validates persisted rows in the isolated database. Do not equate automation focus with screen-reader speech.

Windows verification: 1,191 unit and 151 compatibility tests passed. The UI configuration suite passed 40 cases after adding foreground checks. The SQLite gate passed 139 compatibility and 186 unit cases (overlap with the solution). Local `2.0.0-nightly.local.20261228125433` passed packaging, metadata, checksum and license checks without installation.

The initial live `All` run on the **previous** local build (`20261228114353`) passed 66 of 82 expanded cases; 16 failed. These included obsolete selectors and fixtures, a driver disconnect and a blocked subsequent launch. The orphaned process was confirmed to belong to the temporary copy before shutdown. Baseline evidence: `dotnet/artifacts/windows-ui/be7936f9f59a4d4f9aa4d6faeee418a6/windows-ui.trx`. A regular solution run reports 74 skipped opt-in methods before expanding their data rows.

On the new local nightly, all 16 previously failing cases plus the expanded invalid-date/correct-and-save reminder case passed (17/17; `dotnet/artifacts/windows-ui/audit-20261228-workspace-1/windows-ui.trx`). No test app or driver remained running. This was a targeted rerun, not a clean 82-case run of the new binary. Repeat `-Profile All` before beta, and separately verify speech with NVDA and Narrator.

### Direct card actions, reminders and committed writes (2026-12-28)

- Detail, History, Fuel, Reminders, Maintenance and Documents use the same commands and dialogs on the card and in the standalone workspace. Removing the host-only visibility switch resolves the earlier mismatch with keyboard shortcuts. The dialog remains modal; no inline form or new keyboard handler was introduced.
- Headless tests activate all 18 create, edit and delete buttons with Enter and cancel with Escape. They check focus, single dialog ownership, zero writes, empty lists with and without a vehicle, and the width of rendered rows at a shell width of 680 logical pixels. These are not screen-reader or high-DPI results.
- The repeating-reminder action names the actual next date using the same calendar calculation as the write. Czech and English tests check leap day, failed save and retry. A row whose date no longer matches the in-memory reminder cannot advance it. The SQLite conflict checks remain separate.
- A committed transaction with a failed display refresh now returns a warning to the caller. All six editors close without repeating the write. The workspace and shell keep the warning after both save and deletion. The automated fault is an exception in the background refresh callback after commit, not a simulated power failure.

Windows verification: local `2.0.0-nightly.local.20261228134214`, 1,209 unit, 151 compatibility and 40 UI configuration tests passed. The solution skipped 76 opt-in UI cases. The SQLite gate repeated 139 compatibility and 202 unit cases. The published license, installer checksum and metadata checks passed without installation.

Appium `Cards` passed 3/3 on isolated copies, including keyboard entry to all six editors and cancelling vehicle deletion from both hosts with a check of the stored vehicles. Local evidence: `dotnet/artifacts/windows-ui/74d94e3cbba14532ab5edfc02368319b/windows-ui.trx`. A separate live run passed 7/7: saving from each of the six standalone workspaces and opening the maintenance templates. It also checked managed-attachment replacement and cancellation in Documents. Local evidence: `dotnet/artifacts/windows-ui/audit-20261228-cards-standalone/windows-ui.trx`. No test application or driver remained running. See [manual accessibility checks](ACCESSIBILITY.md#actions-on-cards-and-standalone-windows).

## Remaining Validation Before Beta

The archive/package follow-up and its 9-10 September verification are recorded in
[IMPORT-SAFETY.md](IMPORT-SAFETY.md): 852 unit, 83 compatibility and 37 UI
configuration cases passed; live Core passed 6/6 on repeat. The first Core run's
backend disconnect is preserved separately, along with the safe-teardown correction.
The September nightly was `2.0.0-nightly.local.20260909215058`. These results narrow the
following list; they do not close it wholesale.

- Follow-up: the process-termination part of restore safety now has a journal, repeatable rollback and real child-process kill regressions, described in [RESTORE-RECOVERY.md](RESTORE-RECOVERY.md). Physical power loss and filesystem durability remain distinct validation work; do not advertise power-loss-atomic restore. The actual safety directory is `data/import-backups/<id>/`; preserve it with the journal on failure.
- Exercise the new emergency restore from File with NVDA and Narrator using disposable data only. Check the startup error, source and destination, initial Cancel focus, refusal of an incomplete backup and the location of preserved files after successful recovery.
- ZIP expansion/entry-count limits and bounded legacy imports have focused regressions; see [IMPORT-SAFETY.md](IMPORT-SAFETY.md). Numeric boundary tests are not exhaustive fuzzing. The fleet runs above do not cover extreme attachment volume, very long text, highly skewed fleets or a memory-constrained host. Archive bounds are not a total memory guarantee.
- The NTFS capacity runs cover normal and emergency restore. The late emergency allocation is not a failed commit-marker write. Zero free clusters, metadata-only failures, failure to remove scratch files and other filesystems are not covered by these runs.
- The complete extended UI suite, native Windows focus and speech after a failed save with NVDA/Narrator, high contrast/scaling, real installer update/relaunch and macOS/Linux/Android execution remain independent acceptance work. Current TextBox/UIA and native-tray limitations remain in `ACCESSIBILITY.md`; no new ACR conformance claim is made.

## Implementation References

- [SQLite online backup API](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/backup) is used instead of copying a potentially WAL-backed live file.
- [SQLite transactions](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/transactions) inform the consistent read snapshot and rollback boundaries.
- [Accessibility checklist](ACCESSIBILITY.md) remains the technical contract; this audit does not replace manual assistive-technology evidence.
