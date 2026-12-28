# Vehimap 2.0 Accessibility Checklist

Vehimap is accessibility-oriented and screen-reader-first, but it is not yet a formal
accessibility conformance product. This document is the working checklist that keeps
the Avalonia UI aligned with the official accessibility model while we collect evidence
for a future ACR/VPAT-style report if one is needed.

### Update checks and unsaved forms

- With a slow connection, open Application > Check for updates. Check that Cancel update check has focus and Escape returns to the vehicle list without a late result. Repeat and wait: the same window announces the result via a polite live region, with focus on Copy details, never Install. Check Ctrl+Shift+C and Tab in both languages. Check Escape again after the result appears.
- Open a workspace in its own window, edit an entry, and try to close the workspace or main window behind it. The draft must remain usable with its original focus. Save with Ctrl+S or explicitly discard with Escape in the editor. Repeat for Settings, maintenance completion and the starter bundle, using each dialog's own confirmation action.
- Repeat on Windows with NVDA and Narrator. Automated focus and UI Automation property checks do not prove the timing or content of speech.

### Actions on cards and standalone windows

- On Detail, History, Fuel, Reminders, Maintenance and Documents, check the same controls on the card and in the separate window. With NVDA and Narrator, Tab to Create, open exactly one editor and press Escape. Vehicle detail returns to the initiating button, other populated lists to the selected row. Check the first entry in an empty list too. A menu command to add a vehicle returns to the vehicle list.
- Cancel vehicle deletion with Escape in both hosts. Check the initial safe action, the identity in the message, focus back on Delete and unchanged data. Repeat at 200% and 400% scaling: long labels, names, notes and amounts should remain reachable.
- For a repeating reminder the button's name includes the target date. Help explains the immediate save. Compare the spoken date with the saved date in both languages. A one-time reminder cannot advance. If refreshing a saved change fails, check that the status announces the reload instruction, not a second invitation to save.

### Vehicle identity and focus across lists

For deletion, use two vehicles with the same name but different plates. With NVDA and Narrator, check that Cancel has initial focus, the complete confirmation text is reachable from the keyboard, and the vehicle name, make/model and plate can be read for both a vehicle and a single entry. For a vehicle, verify the count includes closed as well as open faults. Press Escape and verify the original selection and keyboard focus. A cleanup warning must not suggest repeating a successful deletion.

- With NVDA or Narrator, select different vehicles in the dashboard's due dates, costs and audit lists. Move from each list to the shared actions. Check that the accessible name includes the intended vehicle and that F2 from the list opens that vehicle. F2 in the left vehicle list must instead use its own selection.
- Cancel with Escape and repeat with Ctrl+S. Verify the original list and row are announced after the modal closes. If the edited audit issue is gone, verify an available row or the empty-list fallback receives focus. In a workspace with its own Ctrl+H or Ctrl+R binding, check that the shell does not also open another window.
- Type an unmatched query in vehicle search. Focus must stay in the field and fleet deadlines must remain available. Open a hidden related record and check the status announcement, then try a removed target and verify no unrelated editor opens.

### Reading a loading error

With an isolated unreadable dataset, open File with F10 and choose Data loading error details. Check the localized heading and field name with NVDA and Narrator. The read-only text should have initial focus at the beginning. Read the full path, select and copy it, then use Tab to reach Close, Shift+Tab to return, and Escape to dismiss. Verify focus returns to the vehicle list. The action should disappear after a successful reload. F5 and the File menu must remain usable without enabling ordinary backup import over an unreadable database.

### Incomplete backup confirmation

- For an ordinary restore with missing managed files, verify the additional dialog names the risk, presents the missing file count, source and destination, and focuses Cancel. Enter on initial focus and Escape both cancel. Tab moves to the read-only, scrollable message, then to the distinct action to restore an incomplete backup. An emergency restore must not offer that action.
- Check keyboard focus, the post-restore status and the affected documents in Audit with disposable data and NVDA/Narrator. The headless dialog tests do not validate speech or the native picker.

### Restore notices

- After a failed restore or one needing attention, focus starts at the beginning of a read-only, scrollable message. Verify line navigation, Ctrl+A and Ctrl+C, Tab to the single Close button, Escape, and return to the shell. A notice cannot confirm or repeat a restore. Destructive confirmations still focus Cancel.
- With NVDA and Narrator, check the difference between an unfinished rollback and an installed backup awaiting cleanup. Verify that old workspace contents are unavailable while suspended and that navigation returns after a successful reload. Headless checks do not prove spoken output.

### Vehicle bundle and recommended templates

- Check the post-create offer, Vehicle menu, vehicle detail and Maintenance > Recommended. The list is the first focus target. Shift+Tab there reaches Close. Space changes the checked state; Ctrl+A and Ctrl+Shift+A change the selection, but Ctrl+A in a text box must select text only.
- Confirm with NVDA and Narrator that the focused item and inclusion state are distinguishable. Errors use an assertive status, the count uses a polite status. Ctrl+S must select the first invalid checked item, reveal its field and keep all other edits. Check currency, month/year and distance labels in both languages.
- Check stacked panes and scrolling with scaling and long titles. A failed write must keep the selection and draft available. A successful retry must close only once. The Windows UI profile is `Bundle`; it does not verify speech.

### Maintenance completion

- The active window owns the request even when the shell and a separate workspace share the view model. Opening the dashboard action can change the selected tab before the dialog is shown.
- Completion uses the shared editor lifecycle, not its own key handler. The first field's help identifies the vehicle and service. Shift+Tab reaches Cancel from the date and returns to the date from the odometer. The cost label and accessible name include the currency.
- Earlier service dates and lower readings are compared with the same plan's previous service, not later fuel entries. On validation failure check the announced minimum and focus. On write failure check the live error, retained values and focus on the date. Duplicate submissions and cancellation are blocked during a pending write. A committed save followed by a refresh warning must not invite another save.
- On the dashboard use Tab to reach upcoming dates, select a service and press Ctrl+L. After Cancel or Save check focus on the deadlines list and the same plan if still present, not the former row number.
- Start at the completion date. Check the odometer name includes its display unit. With history off, Tab from the checkbox goes to Save and Shift+Tab returns to the checkbox. No hidden price error should remain. Re-enable history: Tab should reach the cost again, with any draft intact. Escape returns to the originating action in the separate Maintenance window.
- Run the live Windows profile `Maintenance` and also verify speech with NVDA/Narrator. UI Automation focus and names alone are not evidence of speech output.

### Entry deletion and attachment errors

History, fuel, reminders, maintenance plans and documents use the same keyboard-reviewable confirmation as vehicle deletion. The active workspace owns the dialog. Cancel receives initial focus; Tab exposes the message with the vehicle and entry, and Escape returns to the list. A managed copy warning must be part of the readable message. File selection and attachment validation errors keep the draft open and request focus on the path field. See the [manual protocol](accessibility/manual-test-protocol.md) for speech checks; focus assertions alone are not screen reader evidence.

When replacing a managed document attachment, the editor owns the confirmation. The message identifies the document, both paths and whether the file will travel with backups. Cancel has initial focus. Escape returns to the editable source/path field, not the underlying list. Verify announcement of the updated path label, availability and validation status in both attachment modes. The Windows UI `Documents` profile checks keyboard focus and persistence, not speech.

## Conformance status

- Current status: accessibility-oriented / pre-conformance.
- ACR-ready evidence work has started in `dotnet/docs/accessibility/`. The current
  target format is a VPAT 2.5Rev INT draft with supporting WCAG2ICT/2.2 AA matrix,
  remediation backlog and manual test protocol.
- Primary validation target: Windows 11 with NVDA, with Narrator as a secondary check.
- Future validation targets: macOS with VoiceOver and Linux with Orca after Windows 2.0
  storage and UI stabilization.
- We do not claim formal WCAG, EN 301 549, Section 508, or VPAT conformance yet.
- Any customer-facing ACR must remain a draft until the manual assistive-technology
  evidence pass is complete and reviewed.
- Known exceptions must stay documented, tested, and either retired or explicitly kept.
- The current `TextBox UIA text fallback` is an explicitly temporary workaround for
  [AvaloniaUI/Avalonia#9770](https://github.com/AvaloniaUI/Avalonia/issues/9770). It
  improves practical NVDA usability in nightly builds, but it is not acceptable as a
  final answer for a formal ACR/VPAT claim.

## Fault and repair dialogs (2026-09-09)

The new desktop fault overview and action-specific modal editor reuse the shared
dialog lifecycle. They expose standard controls, explicit names/IDs, required
fields, a heading, live validation status and scrollable forms. Only Shift+Tab
from the first logical field cycles to Cancel; other fields keep their normal
order. The detail entry has a short visible label and a full accessible name.

On completion, the history selector describes the fault and original schedule.
Existing entries have distinct numbered labels with the date, work, odometer
and price when present. Tab reaches a read-only preview including the note;
fields for a new history entry are hidden until that option is selected again.
Rescheduling to the same date retains the draft and focuses the new date field.
The history editor also targets the date if it precedes the fault's discovery.

The [pending repairs evidence](accessibility-evidence/2026-09-09-pending-repairs.md)
records two live Appium paths and their limits. Manual NVDA/Narrator speech,
contrast and scaled-layout checks remain required; passing driver assertions
does not establish conformance.

## Desktop framework review (2026-12-20)

Desktop now uses Avalonia **12.2.2**. Changes since 12.1.2 relevant to our checks:

- [12.1.3](https://github.com/AvaloniaUI/Avalonia/releases/tag/12.1.3) fixes Windows
  UIA selection reporting (#22151). [12.1.4](https://github.com/AvaloniaUI/Avalonia/releases/tag/12.1.4)
  adds MenuItem expand/collapse and invoke (#22295), fixes focus after closing an
  overlay (#22345) and exposes headings and list metadata to AT-SPI (#22383).
- [12.2.0](https://github.com/AvaloniaUI/Avalonia/releases/tag/12.2.0) exposes
  LabeledBy to Windows UIA (#22671), skips disabled controls in Tab navigation
  (#22795) and keeps tab strips reachable (#22466).
- [12.2.1](https://github.com/AvaloniaUI/Avalonia/releases/tag/12.2.1) improves
  accessibility activation of list items and tabs on macOS (#22904).
  [12.2.2](https://github.com/AvaloniaUI/Avalonia/releases/tag/12.2.2) reports
  position and set size on Windows (#23122), fixes popup focus reporting (#23096)
  and enables ListBox scrolling through automation (#23101).

[#9770](https://github.com/AvaloniaUI/Avalonia/issues/9770) is still open.
The [12.2.2 TextBox peer](https://github.com/AvaloniaUI/Avalonia/blob/12.2.2/src/Avalonia.Controls/Automation/Peers/TextBoxAutomationPeer.cs)
still implements IValueProvider, not UIA TextPattern. Keep the temporary text
navigation fallback. Neither general UIA selection fixes nor LabeledBy replace it.

Desktop workaround review for 12.2.2:

- The vehicle, history, fuel, record, reminder, maintenance and repair editors
  now pair each TextBox and ComboBox with its visible TextBlock via
  [LabeledBy](https://github.com/AvaloniaUI/Avalonia/pull/22671). Keep explicit
  localized names, especially when they include context beyond the short label.
  Check for missing or duplicate speech in NVDA and Narrator, including fields
  whose labels change with the selected units. Label controls are not tab stops.
- Track [TextBox issue #9770](https://github.com/AvaloniaUI/Avalonia/issues/9770)
  and [proposed fix #22923](https://github.com/AvaloniaUI/Avalonia/pull/22923).
  Retest caret and selection speech without the fallback once a released build
  implements it, before removing the live region.
- The [12.2.2 ComboBox](https://github.com/AvaloniaUI/Avalonia/blob/12.2.2/src/Avalonia.Controls/ComboBox.cs)
  can change a closed selection with plain arrows rather than opening it. Keep
  the open-on-arrow behavior. UIA scrolling support is not keyboard focus
  restoration, and MenuItem automation does not cover the Windows tray NativeMenu.
  Keep the current list, Alt/F10, dialog and tray focus paths under regression tests.

Local Windows verification (`2.0.0-nightly.local.20261220102339`): UIA reported
the expected Name, LabeledBy and control type for the vehicle name, category
and make/model. Appium passed startup, keyboard F10 return and plain-arrow
category expansion. The pointer-origin F10 scenario timed out once while
acquiring row focus **before** F10 and passed on retry with a longer launch
wait. Watch for recurrence; this is not evidence of NVDA speech output.

Windows x64 check with .NET SDK 10.0.405, isolated Appium 3.9.1, Windows driver
6.3.1 and WinAppDriver 1.2.1: initial VehicleListBox focus, F10 from the list,
and keyboard opening of the category ComboBox passed. The separate pointer/F10
test timed out on both desktop versions. One trace showed focus on the selected
ListBoxItem rather than its parent. The revised test clicks that row, waits for
focus before F10 and checks return to the exact same row; it passed on 12.2.2.
This does not establish NVDA/Narrator speech, all editor flows or tray behavior.

## Desktop framework review (2026-09-06)

The desktop host was upgraded to Avalonia **12.1.2**, independently of the Android/Mobile
12.0.4 baseline below. Relevant upstream changes include the detached-control focus
restore fix (#22113), AccessKeyHandler handling with no focused descendant (#21920),
ComboBox selected-item scrolling (#21764), Windows UIA ExpandCollapseState ordering
(#21693), and decimal UIA value marshaling (#21634).

These are upstream fixes, not evidence of complete Vehimap conformance. Review the
[desktop upgrade evidence](accessibility-evidence/2026-09-06-desktop-avalonia-upgrade.md)
for executed checks and remaining manual validation. Release references:
[12.1.2](https://github.com/AvaloniaUI/Avalonia/releases/tag/12.1.2),
[12.1.1](https://github.com/AvaloniaUI/Avalonia/releases/tag/12.1.1), and
[12.1.0](https://github.com/AvaloniaUI/Avalonia/releases/tag/12.1.0).

Issue [#9770](https://github.com/AvaloniaUI/Avalonia/issues/9770) is still open on
this review date. The released 12.1.2 `TextBoxAutomationPeer` still implements
`IValueProvider`, not the native text provider needed to retire our temporary text
navigation fallback. Keep the fallback and existing keyboard/focus regression tests;
do not remove working accessibility behavior merely because the framework was upgraded.

## Avalonia rules for new UI

- Prefer standard Avalonia controls before custom controls. If a custom `Control` or
  `TemplatedControl` becomes necessary, it must have an automation peer strategy before
  it ships.
- Every interactive control must have a stable `AutomationProperties.AutomationId`,
  including menu items and radio-button based navigation controls.
- Every interactive control must have a human accessible name through visible content
  or `AutomationProperties.Name`. `AutomationProperties.LabeledBy` is allowed for
  label relationships on desktop since 12.2.0. Retain explicit names until verified
  with NVDA and Narrator; a label relationship alone is not speech evidence.
- Any `TextBlock` with an `AutomationProperties.AutomationId` is considered important
  content or diagnostics and must also expose an explicit `AutomationProperties.Name`.
  Do not rely on implicit text extraction for support-oriented summaries or details.
- Any `SelectableTextBlock` with an `AutomationId` is considered a copyable value. Its
  accessible name must include both the user-facing label and the current value through
  a dedicated `*AccessibleName` binding.
- For label + field forms, keep the visible label and accessible name synchronized. Use
  `LabeledBy` where it is stable in our target Avalonia version; otherwise keep the
  explicit `Name` and note the reason in tests or comments.
- Fields that runtime validation truly rejects as empty must expose
  `AutomationProperties.IsRequiredForForm`. Use it only for real required fields or
  explicit conditional requirements, never for helpful-but-optional values.
- Use `AutomationProperties.HelpText` only for non-obvious extra instructions, never as
  the only label for a field. Do not repeat a control's visible name, list its obvious
  choices or explain standard button/list/navigation operation. Repeated tutorial prose
  increases screen-reader noise just as visible prose consumes compact layouts; longer
  usage guidance belongs in the user guide.
- Conditionally disabled controls must use `AutomationProperties.HelpText` to explain
  the prerequisite that enables them. A screen-reader user must not have to infer why a
  field is disabled from visual grouping alone.
- Destructive, data-importing or data-replacing actions must use
  `AutomationProperties.HelpText` to describe the consequence in user language.
  Examples: deleting a vehicle or record, restoring from backup, importing a vehicle
  package into the current data set, or installing an update that will replace the
  running app.
- If one button can perform different actions depending on runtime state, bind its
  help text to the same decision as the visible action. For example, the update-check
  primary action must distinguish opening release notes, downloading a package and
  launching the installer that closes/replaces the running app.
- If a field uses `PlaceholderText` for an example value or filter hint, expose the
  same instruction through `AutomationProperties.HelpText`. Placeholder text is a
  visual hint, not a reliable accessible instruction once the field has focus or
  contains a value.
- `ComboBox` controls inherit a global `AutomationProperties.HelpText` that explains
  arrow-key opening and selection. Keep that global hint unless a specific combo box
  needs a more precise local instruction.
- If a menu item exposes a visible `InputGesture`, it must also expose the same shortcut
  through `AutomationProperties.AcceleratorKey` so assistive technologies can announce
  the accelerator consistently.
- For controls whose visible `Content` or `Header` is localized separately from
  `AutomationProperties.Name`, keep the visible label text inside the accessible name
  whenever practical. This protects speech input and WCAG 2.2 `Label in Name`. The
  main workspace `Open window` / `V okně` buttons have an EN/CS guard because their
  accessible names add the target workspace.
- Windows installer shortcuts must include localized `Comment` metadata in the Inno
  template so icon-only Start menu and desktop surfaces have a text alternative outside
  the running UI. Keep this guarded alongside installer smoke tests.
- Non-interactive but important controls such as `ProgressBar` still need a stable
  `AutomationId`, a human accessible name and short `HelpText` describing what is being
  measured.
- Visible shell context text that orients the user, such as the main window subtitle,
  must expose the same bound text through `AutomationProperties.Name` with a stable
  `AutomationId` so it remains available in UI Automation structure checks.
- Standalone workspace windows must expose their header summary texts through
  `AutomationProperties.Name` and window-scoped `AutomationId` values; use IDs that
  do not collide with the embedded workspace view hosted in the same window.
- Dialog header context that identifies the affected item, selected plan or current
  status must expose the same text through `AutomationProperties.Name` with stable
  `AutomationId` values before the editable form controls.
- Visible form guidance, warning or instruction text must also expose a human
  accessible name and stable `AutomationId`; do not rely on styled text alone for
  orienting screen-reader users.
- Meaningful list item templates whose root exposes
  `AutomationProperties.Name="{Binding AccessibleLabel}"` must also expose
  `AutomationProperties.ItemType`, for example vehicle, document, audit item or fuel
  warning. Use `AutomationProperties.ItemStatus` only for a real status, priority or
  availability value; never use it as a duplicate title, summary or detail text.
- Use `AutomationProperties.LiveSetting` for status changes that should be announced:
  validation errors, save results, import/restore results, update progress and shell
  status. Use `Polite` for routine progress and save/status messages; reserve
  `Assertive` for validation errors, load failures and other blocking errors.
- Data-changing or data-replacing actions must expose consequence-oriented
  `AutomationProperties.HelpText`, not only short button/menu labels. The static
  guard covers restore/import/delete/update actions plus managed-attachment
  conversion and vehicle starter-bundle apply actions.
- Every heading must expose a stable `AutomationId` and a human accessible name. Every
  top-level window or modal dialog must expose exactly one primary heading with
  `AutomationProperties.HeadingLevel="1"`. Long dialogs and dense workspaces may use
  `HeadingLevel="2"` for visible section headings.
- Use `AutomationProperties.LandmarkType` conservatively for the main shell,
  navigation, search areas and primary content. Every landmark must also set
  `AutomationProperties.AccessibilityView="Control"` so it is exposed reliably through
  UI Automation.
- Keyboard access must work without a mouse. `Tab` moves forward, `Shift+Tab` moves
  backward, `Alt`/`F10` opens and closes the main menu, and form text boxes keep normal
  editing navigation.
- Top-level windows must explicitly declare `CanResize`. Standard shell, workspace,
  service-book, settings and editor windows use `CanResize="True"` so high-DPI and
  large-font users can recover clipped content. Only the transient notification
  window may use `CanResize="False"`. Keep that exception under test.
- Update results wrap the actions. Tab reaches clipped details and Page Down
  scrolls them. Download progress keeps Cancel outside the scrolling content.
  Escape and the title-bar close action request the same cancellation. Late
  progress must not replace the cancellation status. Verify live announcements
  with assistive technology independently of headless focus and layout tests.
- Prefer modal dialog editors for complex forms that can otherwise mix with unrelated
  host-window actions. Vehicle, history, fuel, reminder, maintenance and record editors
  now use this pattern. A dialog editor must have one primary heading, first focus on
  the first logical field, `Ctrl+S` for save, `Escape`/`Zrusit` for discard, a live
  status region and an explicit return-focus target chosen by the workflow that opened
  it. Workspace cards must stay overview surfaces with lists, details and actions, not
  inline form hosts.
- An editor opened from a standalone workspace must use that workspace window as
  its modal owner, not the disabled main shell. Return focus is resolved inside
  the same workspace after save/cancel; shared focus events must not target hidden
  or disabled workspace views. UI tests scope selectors to the dialog without
  activating it to manufacture a passing focus assertion.
- The editor dialog tab order must stay standard. The only intentional boundary override
  is `Shift+Tab` from the first logical field to the `Zrusit` button; from every other
  field, `Shift+Tab` moves exactly one previous control in normal tab order.
  Editor footer buttons must be ordered Save, Cancel, with Cancel last. Forward
  `Tab` from Cancel must return to the first field: the reverse-boundary rule must
  never skip a Save button that still follows Cancel in the actual control order.
  The source contract and live six-editor theory cover both directions.
- Text fields must stay standard Avalonia `TextBox` controls. Until Avalonia exposes
  enough native UIA text/caret information for our NVDA target, see
  [AvaloniaUI/Avalonia#9770](https://github.com/AvaloniaUI/Avalonia/issues/9770), the
  desktop shell may add a tested live-region fallback that announces field name, caret
  position and nearby characters after keyboard navigation. This is a temporary
  `TextBox UIA text fallback`, not a replacement for standard controls. While present,
  its EN/CS selection counts must use the shared pluralization service and its caret,
  selection and snippet boundaries must use Unicode text elements so emoji and combining
  sequences are not announced as split UTF-16 code units.
- Prefer Avalonia `HotKey`, `KeyBinding` and commands. A manual `KeyDown` handler is an
  exception, not the default.
- Interactive controls with explicit fixed `Width`, `Height`, `MinWidth` or
  `MinHeight` must not drop below 24 px. Action panels that size button slots through
  `WrapPanel.ItemWidth` or `WrapPanel.ItemHeight` must follow the same floor. The guard
  test intentionally treats this as a minimum target-size floor; manual pointer testing
  is still required before a customer-facing ACR.
- Custom visual styles must keep a visible focus state. `RadioButton.tab-header`
  reserves a four-DIP border for both selected and unselected tabs. Focus changes
  the outline, not the control size. The standard radio indicator and text weight
  distinguish selection from focus.
- Use dynamic resources for desktop view colors and secondary text opacity. The
  contrast preference removes decorative tints and dimming and selects black on
  white or white on black for custom surfaces. This is not exact replication of
  user-defined Windows colors. Keep standard Fluent selection and control states.
- `DesktopContrastAndLayoutTests` checks resolved opaque brush pairs (3:1 outline,
  4.5:1 text), not pixels or every template state. Its small client areas exercise
  reflow, resize with focus, F10 and forward/reverse tab navigation. A narrow
  workspace may still require horizontal scrolling. Follow the [manual protocol](accessibility/manual-test-protocol.md#desktop-contrast-and-scaling)
  before reporting results for Windows contrast themes or high DPI.
- Initial vehicle-list focus must yield to earlier navigation, including F10.
  `Initial_focus_keeps_early_menu_navigation_but_defaults_to_vehicles` checks
  both initial focus and return from the menu after the startup timer fires.
- Modal forms use `DialogLayout.RegisterForm`. Mark field grids with
  `form-columns` in reading order. Preserve controls and focus when stacking
  fields; keep Save/Cancel outside `form-fields`. An overflowing `form-message`
  must be keyboard-scrollable and named. Short messages are live regions,
  not extra Tab stops. `DesktopFormLayoutTests.cs` covers the seven editors,
  Settings and maintenance completion. Do not equate headless layout tests
  with manual DPI, text scale or assistive technology results.
- Do not encode critical state only with color, icon shape, visual position or tooltip.

## Documented keyboard/focus exceptions

These exceptions exist because they protect observed NVDA/Appium behavior in the current
Avalonia shell. New entries require a regression test.

- `MainWindow.axaml.cs`: global `Alt`/`F10` menu open/close, return focus to the previous
  non-menu control and do not put menu roots in normal `Tab` order.
- `MainWindow.axaml.cs` and `App.axaml`: tab header keyboard behavior and visible focus
  styling for the custom radio-button card strip. Keep until a native `TabControl`
  prototype proves better with NVDA and forced-colors evidence.
- `MainWindow.axaml.cs`: boundary focus between vehicle filters, the vehicle list and
  selected workspace tab header. The list and the active row count as one stop.
  Without the reverse boundary, Shift+Tab on a row could land back on the list
  rather than the last filter. `Reduced_viewport_keeps_shell_navigation_visible_and_selected_vehicle_intact`
  tests both starting points. Leave modified shortcuts and arrow navigation alone.
- Retired exception in `WorkspaceViewBase.cs`: no manual reverse jump to the shell
  header. Shift+Tab on a list or action must reach the preceding enabled control,
  even in a separate workspace window. `Workspace_traversal_returns_to_the_previous_control_in_shell_and_modal`
  checks both directions on the 13 non-detail cards and in the reminders dialog.
  With a reader, verify the previous control is announced, then return with Tab.
  After a cancelled reminder, the selected row must remain reachable. A partial
  reminder date must keep the editor open with focus on the date and a live error.
- `KeyboardAccessibilityHelper.cs`: let text boxes keep standard cursor/editing keys,
  let combo boxes open with plain up/down arrows and provide the temporary `TextBox UIA
  text fallback` live region for caret context. The helper is registered on every
  top-level window that has keyboard shortcuts and resolves controls through logical,
  templated and visual tree parents before a global shortcut can handle the key.
- `EditorDialogFocusHelpers.cs`: shared dialog-editor lifecycle and boundary behavior
  for first focus, `Ctrl+S` save, `Escape` discard and `Shift+Tab` only from the first
  logical field to the cancel button. This exists so all evidence editors can leave
  read-only overview screens without losing the predictable keyboard loop; new editor
  dialogs should reuse the helper instead of adding one-off tab traps.
- `AvaloniaTrayService.cs`: native Windows notification-area context menus are exposed
  by Avalonia as `TrayIcon` + `NativeMenu`, not as normal Avalonia controls. In NVDA
  testing the menu can open without announcing itself until the user presses an arrow
  key, so Vehimap does not treat the native tray menu as a screen-reader-first path.
  The accessible path is `Aplikace -> Akce na liste` or `Ctrl+Shift+Y`, which opens
  the standard Avalonia `TrayActionsWindow`. Keep the native tray menu short and do not
  add accessibility-only items inside it, because they are discovered only after the
  problematic menu-open step.
- On a second launch or tray activation, prefer the innermost open modal dialog.
  Do not switch tabs, hide a draft or steal focus from an active text field.
  A startup timer must not hide a window explicitly opened during that delay.
  If the native presenter fails, the fallback notification exposes its title
  and message to automation and uses a polite live region without activation.
  Check announcement timing and focus with NVDA and Narrator separately.
- `ModalWorkspaceWindowHelpers.cs` and app-level dialogs: `Escape` closes modal windows
  only when it is safe for the current workflow.
- `VehicleStarterBundleWindow.axaml.cs`: list keyboard shortcuts for selecting/clearing
  bundle items.
- `ServiceBookWindow.axaml.cs`: modal service-book keyboard commands that mirror the
  visible buttons.

## Android and TalkBack framework status

Last verified package: `Avalonia 12.0.4`.

**Upstream update, 2026-12-20:** [Avalonia 12.2.0](https://github.com/AvaloniaUI/Avalonia/releases/tag/12.2.0)
added [Android role mapping](https://github.com/AvaloniaUI/Avalonia/pull/22681)
including Button, and accessibility focus reporting (#22849). Version 12.2.1
also addresses node parenting (#23009) and focus requests (#23054). These are
candidates for the next physical TalkBack check, not results from our pinned APK.

The first Android nightly uses standard Avalonia controls and exposes accessible names,
actions and selection state through Avalonia automation peers. On the tested Android 16
device, TalkBack reads the control name and the double-tap action hint, but does not
always announce the standard role. For example, the reload action is a real Avalonia
`Button` with a `ButtonAutomationPeer`, yet TalkBack does not say "button".

This is tracked as an Avalonia Android backend limitation, not as a reason to append
localized words such as "button" to visible labels, accessible names or help text.
Avalonia 12.0.4 populates Android `AccessibilityNodeInfo.ClassName` from
`peer.GetClassName()` but does not map `peer.GetAutomationControlType()` to a native
Android role. Source inspection confirmed that Avalonia 12.1.0 still uses the same
class-name path and does not yet provide the missing role mapping. Vehimap therefore
must not add application-specific automation peers or Android class-name overrides just
to mask this framework behavior.

The compact shell keeps four persistent text-labelled destinations (`Home`, `Vehicles`,
`Alerts`, `More`) with at least 48 device-independent pixels of touch height. Vehicle
evidence is reached through a separate vehicle hub instead of a desktop tab strip.
Inline mobile editors are prohibited: every future create/edit workflow must be a
dedicated full-screen or modal route with explicit Save, Cancel and Android Back behavior.
System Back is handled through Avalonia `TopLevel.BackRequested`, not a Vehimap-specific
Android dispatcher callback. A physical Android 16 smoke confirmed that three-button Back
returns `Vehicles` to `Home`, while Back from `Home` exits; gesture navigation must use the
same route contract.
The complete mobile interaction contract is in `MOBILE.md`.

Framework source references:

- [Avalonia 12.0.4 Android accessibility bridge](https://github.com/AvaloniaUI/Avalonia/blob/12.0.4/src/Android/Avalonia.Android/AvaloniaAccessHelper.cs#L195)
- [Avalonia 12.1.0 Android accessibility bridge](https://github.com/AvaloniaUI/Avalonia/blob/12.1.0/src/Android/Avalonia.Android/AvaloniaAccessHelper.cs#L234)

Every Android/Mobile Avalonia package upgrade must repeat the Android TalkBack role smoke before the
version is accepted:

- install the current Android nightly on a physical device with TalkBack enabled;
- verify that buttons, selectable vehicle cards/lists and future tab controls announce
  their role, name, state and available action;
- inspect the Android accessibility tree when speech and control semantics disagree;
- update the verified package version above and the Android evidence log;
- retire this exception only after the standard Avalonia controls expose correct roles
  without Vehimap-specific label or peer workarounds.

This limitation prevents an Android `Supports` claim for affected name/role/value
requirements. It does not change the Windows evidence status, and it is not addressed
by adding the control type to user-visible text.

## Destructive confirmations and editor errors

- The shared confirmation window starts on the non-destructive action (Cancel or Keep editing). Do not assign a default destructive button. Tab cycles through the read-only message, explicit confirmation and cancellation; Escape cancels. Present both paths in the restore message. Own the dialog from the active workspace, not a disabled parent.
- A failed editor write must keep the draft, clear the busy state, expose the localized error through the status control and return focus to a visible input. Validation still targets the specific invalid field. For repairs the fallback depends on the action: title, planned date, history selection or reason.
- Automated keyboard and UI Automation checks are not proof of speech. Follow the [manual protocol](accessibility/manual-test-protocol.md#destructive-actions-and-failed-writes) with each reader.

## Temporary TextBox fallback retirement

The `KeyboardAccessibilityHelper.cs` live-region fallback for text editing exists only
because Avalonia currently does not expose enough native UIA caret/text navigation
information for screen readers in our tested scenario:
[AvaloniaUI/Avalonia#9770](https://github.com/AvaloniaUI/Avalonia/issues/9770).

Retire this fallback when all of the following are true:

- The upstream Avalonia issue is closed or otherwise confirmed fixed for the desktop UIA
  path.
- Vehimap has upgraded to an Avalonia version that contains the fix.
- Manual NVDA testing confirms that standard `TextBox` cursor navigation announces
  characters, words, selection and caret context without the Vehimap live region.
- The Appium accessibility regressions still pass after removing the fallback.

Retirement work must remove the live-region code from `KeyboardAccessibilityHelper.cs`,
remove or rewrite tests that assert `TextEditingLiveRegion`, and update this document
from `accessibility-oriented / pre-conformance` toward the then-current conformance
position. Until that happens, the fallback remains a documented exception, not a
conformance strategy.

## Evidence log

Manual evidence lives in `dotnet/docs/accessibility-evidence/`. Each run should record:

- date, build, release channel and commit;
- screen reader and operating system;
- scenarios tested;
- pass/fail result;
- known issues or temporary exceptions.

ACR-ready planning documents live in `dotnet/docs/accessibility/`:

- `README.md` describes the evidence set and its non-certification status.
- `acr-vpat-int-draft.md` is the working VPAT 2.5Rev INT draft.
- `wcag2ict-22-aa-matrix.md` tracks WCAG2ICT / WCAG 2.2 AA criteria for non-web software.
- `a11y-remediation-backlog.md` keeps known gaps and temporary exceptions visible.
- `manual-test-protocol.md` defines the repeatable Windows NVDA/Narrator and keyboard-only pass.

## Official references

- [Avalonia accessibility](https://docs.avaloniaui.net/docs/app-development/accessibility)
- [Avalonia focus](https://docs.avaloniaui.net/docs/input-interaction/focus)
- [Avalonia keyboard and hotkeys](https://docs.avaloniaui.net/docs/input-interaction/keyboard-and-hotkeys)
- [Avalonia TrayIcon](https://docs.avaloniaui.net/controls/navigation/trayicon/)
- [Avalonia Android platform guide](https://docs.avaloniaui.net/docs/platform-specific-guides/android)
- [Android custom view accessibility](https://developer.android.com/guide/topics/ui/accessibility/views/custom-views)
- [Avalonia Linux platform guide](https://docs.avaloniaui.net/docs/platform-specific-guides/linux)
