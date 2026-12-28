<!-- SPDX-License-Identifier: GPL-3.0-or-later -->

# Vehimap Manual Accessibility Test Protocol

This protocol describes the manual evidence required before publishing a
customer-facing Accessibility Conformance Report.

## Test Environments

- Windows 11 + NVDA, current stable version.
- Windows 11 + Narrator.
- Keyboard-only without a mouse.
- Windows high contrast / forced-colors mode.
- Windows display scaling at 200% and 400%, plus larger system text where
  available.
- Future passes: Android screen reader, macOS VoiceOver and Linux Orca.

## Desktop contrast and scaling

Record the build, language, monitor resolution, display and text scale, contrast
theme, input method and reader. Use disposable data with several vehicles and
long names. Keep the original display settings and restore them after the run.

1. Repeat with standard light/dark and light/dark Windows contrast themes.
   Switch while the app is open. Check selected vs focused vs hovered tabs,
   selected list items, validation errors, dimmed descriptions and disabled actions.
2. At 200% and 400% where available, resize from wide to narrow and back with
   focus in search. Verify the same vehicle is selected. Tab from the list to
   the active tab, press F10 twice, Shift+Tab back, then Tab twice to Open
   window. From both the list itself and a row reached by arrow keys, check
   that one Shift+Tab reaches the Hide inactive vehicles checkbox without
   changing selection. Record clipping, two-axis scrolling, hidden focus or lost speech.
3. Check all workspaces, especially the last action in each editor, with the
   keyboard and with NVDA and Narrator separately. Check a long tray status,
   Shift+Tab from Show main window, the last action, Close and Escape.
4. On monitors with different scaling and origins, check the app-owned
   notification fits the working area. Record native Windows notifications
   separately. Do not count headless viewport tests as manual results.
5. On a fresh start press F10 as soon as the window is available. Wait a
   second. Check that the menu retains focus and F10 restores the prior
   control. Repeat without early input; expect the vehicle list.
6. In each editor type a draft, focus the last field, shrink the window and
   enlarge it again. Check text, focus, wrapping, Save/Cancel and reverse Tab
   from the first field. Verify attachment paths with a long filename.
   In Documents, edit a disposable managed copy. Switch to External path.
   Check that the field announces the new label and that a missing file
   returns focus with an accurate error. Choose a valid local file outside
   the managed folder. Press Ctrl+S. Expect Cancel first; Tab to read both
   paths and the warning about backups and vehicle packages. Press Escape.
   Check the path field, draft and original file are intact. Repeat with
   a new managed source and verify the different confirmation text.
7. In Settings try an invalid reminder value with Ctrl+S and Ctrl+B. Verify
   the error and the field are visible and announced. Check the backup button
   after the retention field. With long vehicle/plan names, try an invalid
   completion date. Check that a clipped message is reachable by Tab and
   Page Down, and that a short one introduces no extra stop.
8. In both languages open Check for updates. With a delayed response, check
   Cancel update check has focus. Press Escape and verify the vehicle list
   keeps focus even after the response would have arrived. Retry and listen
   for the result in the same window. Expect focus on Copy details even if an
   update is offered. Check Tab, Shift+Tab and Page Down at a narrow width,
   then press Escape and check vehicle-list focus.
9. In an isolated test installation with a known update, check speech for
   download, verification and cancellation. Repeat separately with Cancel,
   Escape and Alt+F4 during a slow download. Check for no repeated progress
   after cancellation, no error prompt, no installer and no exit. Contrast
   this with a failed transfer. Record the update/relaunch path separately.
10. With a draft in a standalone workspace's editor, attempt to close its
   parent via the taskbar. Check the original field, value, speech and Ctrl+S.
   Repeat with Escape in the editor and verify the draft was not saved.

## Core Scenarios

1. Start Vehimap with empty data and with migrated 1.x/2.0 data; verify window
   title announcement and initial focus on the vehicle list or primary action.
   Resize the main window at 200% and 400% scaling and verify that focused content
   remains reachable.
2. Open and close the main menu with Alt/F10; verify normal Tab/Shift+Tab does
   not enter menu roots.
3. Navigate the vehicle list, switch every workspace tab, verify the custom tab
   header focus border/background in standard and forced-colors modes, open every
   `In window` view, verify that the spoken name includes the visible `Open window`
   / `V okně` label, and return focus to the invoking surface.
4. Verify pointer target size and localized shortcut descriptions for shell filters,
   workspace action panels, custom workspace tab headers, dialog action buttons and
   generated installer shortcuts.
5. Create, edit, cancel and save vehicle, history, fuel, reminder, maintenance
   and document records. Verify first focus, Shift+Tab behavior, Escape,
   Ctrl+S, validation errors, window resize behavior and return focus.
6. Exercise text fields with character, word and line navigation; record whether
   the temporary TextBox UIA fallback was needed.
7. Check combo boxes with Up/Down, Alt+Down, Enter and Escape.
8. Run data audit, smart advisor, timeline, global search, service book, cost
   reports and dashboard. Verify list item names, item type/status and open
   actions.
9. Run Settings language/unit/currency changes and confirm localized status
   messages after restart.
10. Run backup export, restore, vehicle package import/export, managed-attachment
   conversion, starter-bundle apply, data health check, update check and update
   install progress. Verify that screen-reader help text describes whether the
   action imports into, replaces or adds data to the current data set before
   activation, and then verify confirmation, cancel and final status messages.
11. Trigger notifications and tray action alternatives. Use `Aplikace -> Akce na
    liště` / `Ctrl+Shift+Y` as the supported screen-reader path.
12. Export calendar, service book HTML, cost TSV/HTML and printable vehicle
    report; verify labels, units and user-entered data preservation.
13. In Faults and planned repairs, reschedule to the same date. Check the
    error, focus on the new date and preservation of the reason. Complete
    a fault using one of two same-day history entries with similar names.
    Listen for the fault context, item number, units and price. Tab to read
    the note and Shift+Tab back. Switch to new work and back, checking the
    tab order and retained draft. Verify actual and planned dates after save.
    In History try a date before discovery; check the spoken error and focus.
14. Open a maintenance deadline from the dashboard with Ctrl+L. Check the
    date field's vehicle and service context, odometer unit and price currency.
    Try an earlier date and lower reading. Verify each spoken error and focus.
    Cancel and check the same deadline. Then save and verify the same service
    remains selected if still listed. With a simulated write failure on test
    data, verify that the note and cost survive, focus returns to the date and
    one retry creates exactly one history entry.
15. Open Vehicle > Vehicle bundle, then repeat with Maintenance > Recommended.
    Listen for list focus, Space to toggle and the updated checked count. Edit
    two checked templates to share a title. Ctrl+S must report the collision
    and focus the second title, including at high scaling. Ctrl+A here must
    select the text, not check all rows. Rename, verify a rejected interval,
    correct and save. Check the return target and that each row was added once.
    Repeat with Escape instead of saving and verify nothing was added.

## Destructive Actions And Failed Writes

Use only a disposable copy with synthetic records and attachments. Never damage a
real database or fill the system drive. Repeat in English and Czech with each
screen reader. Note the actual speech and focus separately.

1. Select a backup using the native picker for ordinary and emergency restore.
   Verify Cancel has focus. Press Enter and check that nothing changed. Reopen,
   press Tab and read both paths, including the end of long paths. Select and
   copy the message. Escape must cancel; a deliberate confirmation must still
   be reachable by keyboard. For a readable destination, try a backup with
   two documents sharing one missing managed file. Confirm the first dialog.
   The second should report one missing file, start on Cancel and allow
   Escape without changes. Repeat with explicit consent and check the warning,
   safety location and affected documents in Audit.
2. With the unreadable fixture, reject an incomplete backup and check the
   announcement. Then restore a complete backup. Verify the selected vehicle,
   its attachment and the reported location of preserved originals.
3. From a separate vehicle detail window, choose Delete. Verify the vehicle and
   consequences in the message, cancel and check focus on the initiating button.
   Confirm that the vehicle is still present. When discarding edits verify that
   the initial action instead keeps the draft.
4. On an isolated write conflict or temporarily blocked save, record whether
   the error is heard, whether busy status clears and which field receives
   focus. Verify the draft is intact. Retry only after resolving the cause;
   never overwrite a newer revision to test a retry.
5. In History, Fuel, Reminders, Maintenance and Documents, try deleting a
   selected entry. Review the vehicle and entry from the message field. Check
   that Enter on initial focus cancels. Repeat with Escape from the message.
   Verify list focus and that the same entry remains selected. Include a
   managed document and check the warning about deleting its last copy.
6. In a document draft, enter a non-local path and try to save. Check the
   localized error and path focus; correct the path without losing the title.
   Check that a file type without direct opening offers folder access and that
   removing an external link does not remove the original.

## Evidence To Record

For each run, save a note in `dotnet/docs/accessibility-evidence/` with:

- date, commit and build/channel;
- operating system and assistive technology version;
- data set used;
- scenarios passed and failed;
- screenshots or speech-viewer excerpts when useful;
- whether failures are product bugs, platform limitations or known documented
  exceptions.
