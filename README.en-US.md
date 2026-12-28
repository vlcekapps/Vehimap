# Vehimap

Vehimap is an application for clear vehicle record keeping. It helps you track roadworthiness inspections, insurance validity, service, documents, fuel, costs, reminders, and other important information about a car, bus, motorcycle, or another vehicle.

The application is also built with accessibility for disabled users in mind. It can be operated with a keyboard and is continuously tested with screen readers, especially NVDA on Windows.

## Contents

- [Česká verze](README.md)
- [Who Vehimap Is For](#who-vehimap-is-for)
- [System Requirements](#system-requirements)
- [Installation](#installation)
- [Quick Start](#quick-start)
- [Language And Units](#language-and-units)
- [Key Features](#key-features)
- [Data And Privacy](#data-and-privacy)
- [License](#license)
- [Support And Feedback](#support-and-feedback)
- [Developer Documentation](#developer-documentation)

## Who Vehimap Is For

Vehimap is useful when you want to keep the following in one place:

- your vehicle list,
- inspection and insurance dates,
- service history and maintenance plans,
- documents and attachments,
- fuel, consumption, and costs,
- reminders and an audit of missing or suspicious data.

Your data is stored locally on your computer. Vehimap is not a cloud service and does not send your vehicle records anywhere unless you explicitly decide to do so.

## System Requirements

Published desktop packages are self-contained and include the required .NET runtime. Regular users do not need to install the .NET SDK, .NET Runtime, Avalonia, or PowerShell.

### Windows

- Windows 10 22H2 x64 or Windows 11 x64
- standard user account; administrator rights are not required for the default per-user installation
- Windows is the primary supported and accessibility-validated platform

### macOS

- macOS 14 Sonoma or later
- the `osx-arm64` package for Apple Silicon, such as M1 through M4, or `osx-x64` for an Intel Mac
- no separate .NET installation is required

macOS packages currently pass build and structural smoke checks but still await complete native validation, Apple signing, and notarization. Treat them as test packages until that work is complete; macOS may require the first launch to be explicitly allowed in Privacy & Security settings.

### Linux

- 64-bit x86 system (`linux-x64`) with `glibc` 2.17 or later
- an X11 or XWayland graphical session; a native Wayland backend is not currently a supported Vehimap path
- Ubuntu 25.x, Fedora 43, and Debian 13 are Avalonia 12 Tier 1; older supported releases are Tier 2 and Arch Linux is Tier 3

On Ubuntu or Debian, install the desktop libraries with:

```bash
sudo apt update
sudo apt install libx11-6 libice6 libsm6 libfontconfig1 xdg-utils
```

On Fedora:

```bash
sudo dnf install libX11 libICE libSM fontconfig xdg-utils
```

On Arch Linux:

```bash
sudo pacman -S --needed libx11 libice libsm fontconfig xdg-utils
```

A Wayland-only installation may also need XWayland: package `xwayland` on Ubuntu/Debian, `xorg-x11-server-Xwayland` on Fedora, or `xorg-xwayland` on Arch. Minimal distributions must also provide the standard native .NET dependencies, particularly ICU, OpenSSL, `libstdc++`, zlib, Kerberos, certificates, and timezone data. Full desktop installations normally include them already.

The current platform tiers and native libraries come from the [official Avalonia Supported Platforms documentation](https://docs.avaloniaui.net/docs/supported-platforms). ICU, OpenSSL, and other base dependencies for minimal Linux installations are maintained in the [.NET Linux installation documentation](https://learn.microsoft.com/dotnet/core/install/linux).

### Android

- Android 12 (API 31) or later
- an ARM64 phone or tablet; the local development APK also carries x86-64 libraries for an emulator
- no separate .NET or Avalonia installation is required

Android is currently an experimental local nightly for development and testing. It is read-only and currently exposes the vehicle list and vehicle details in its own app data set; a publicly signed Android package is not available yet.

## Installation

### Windows

1. Open the [Releases](https://github.com/vlcekapps/Vehimap/releases) page.
2. Download the `win-x64-setup.exe` installer.
3. Run the installer and complete the installation.
4. Open Vehimap from the Start menu or the desktop shortcut.

### macOS

1. Download the `osx-arm64` or `osx-x64` ZIP for your processor.
2. Extract `Vehimap.app` and move it to Applications.
3. If Gatekeeper blocks the test package, explicitly allow it in Privacy & Security settings.

### Linux

1. Install the system libraries listed above and download the `linux-x64.tar.gz` archive.
2. Extract it, open the resulting directory, and run the `Vehimap` file.
3. If the executable bit was not preserved, run `chmod +x Vehimap` followed by `./Vehimap`.

### Android

At this stage the Android APK is installed locally through developer tools and USB debugging only. Regular users should wait for the first publicly signed mobile release; contributors can follow [dotnet/docs/DEVELOPMENT.md](dotnet/docs/DEVELOPMENT.md).

For everyday use, choose a stable release. Nightly builds are intended for braver testers and may contain work in progress.

A new nightly build is scheduled every day at 02:17 UTC. Once the release succeeds, you can get it by checking for updates in Vehimap Nightly.

## Quick Start

1. After launch, choose `Vehicle` -> `Add Vehicle`.
2. Fill in the name, category, license plate, and any other details you want to track.
3. Add the next roadworthiness inspection and insurance end date to get basic deadline tracking.
4. Use the vehicle tabs to add history, fuel records, documents, reminders, and maintenance.
5. Use the overview screens, dashboard, data audit, and smart advisor to find important or missing information.
6. Back up your data regularly, especially before major changes or updates.

On the dashboard, `F2` edits the vehicle on the selected row of the due dates, costs, or audit list you are using. In the vehicle list on the left, `F2` edits the vehicle selected there. Closing the editor returns you to the original list.

If a filter hides a related item you open, Vehimap relaxes the filter and displays a status message. If the item no longer exists, Vehimap will not open a different record in its place.

Before deleting a vehicle or an entry, check the make, model and license plate in the confirmation dialog. When deleting a vehicle, the fault count includes closed faults. Press `Esc` to cancel. An attachment cleanup warning after a successful deletion means that some files may still be on disk. Do not repeat the deletion.

In an editor, press `Ctrl+S` to save or `Esc` to discard your changes. Trying to close the window behind the editor does not discard your draft.

Choose `Application` -> `Check for updates`. Press `Esc` to cancel while waiting. When the result appears, focus moves to `Copy details`. Checking alone does not start installation. Press `Esc` to close the result.

## Language And Units

Vehimap 2.0 offers Czech and English. Choose the language in the application settings, then restart the application after saving so the change takes effect everywhere. The system-language option uses Czech on a Czech system and English otherwise.

Independently of the language, you can choose kilometers or miles, liters or US/imperial gallons, number separators and currency. Changing the language preserves previously selected units, separators and currency. Distances and volumes are converted for display; changing the currency only changes the amount labels, not the amounts through an exchange rate. Vehicle names, notes and other text you enter are not translated.

## Key Features

### Vehicle Records

Vehimap can manage multiple vehicles at once. Each vehicle can have basic details, status, notes, dates, history, and related records.

### Reminders And Deadlines

The application tracks important deadlines such as roadworthiness inspections, insurance validity, reminders, and service maintenance. Deadlines can be shown in overviews and exported to a calendar.

In desktop nightly 2.0, select a repeating reminder on the **Reminders** tab. The **Advance to** button shows the next date. Activating it or pressing **Ctrl+Shift+N** moves the due date forward by one interval and saves it immediately. To choose another date, use **Edit** instead.

### Documents And Attachments

You can attach documents and files to a vehicle. Vehimap supports both external file paths and managed attachments stored in the application's data folder.

In the 2.0 desktop app, choose a local file. Clearing the external path and saving the document only removes the link. When you confirm deletion of a document, its managed copy is also removed unless another document still uses it. Each new managed copy can be up to 256 MiB.

**Managed copy** includes the file in backups and vehicle packages. Leave the source field blank to keep the current file when editing document details. When replacing the file, check both paths in the confirmation dialog. Press `Esc` to return to the draft without saving.

**External path** stores only a link. Choose an existing file outside the managed attachments folder. When switching from a managed copy, Vehimap removes the old copy after confirmation and a successful save unless another document still uses it. If Vehimap reports that the new file became unavailable during the save, the old copy remains on disk. Check the link before backing up.

Common documents and images such as PDF, JPG and PNG can be opened directly. For other file types, use **Open folder**. If an older document points to a network location, copy the file to your computer and link the document to the local copy.

### Service And Maintenance

Vehimap includes maintenance plans, service history, and a service book. This is useful for everyday vehicles, vintage vehicles, and company or work vehicles.

In desktop nightly 2.0, open **Vehicle -> Vehicle bundle** to add service plans, documents and reminders together. For plans alone, choose **Recommended** in Maintenance. Press Space in the list to check or uncheck an item. **Ctrl+S** saves the entire selection. If an item is a duplicate, rename or uncheck it and save again. To move a vehicle to another computer, use **Export vehicle package** instead.

In desktop nightly 2.0 you can record service after the fact. Use the date and odometer reading **at the time of service**, even if you have refueled since then. The date cannot be earlier or the reading lower than the previous service on the same plan. To correct the previous values, edit the plan. If the save fails, the dialog stays open with your cost and note intact.

Desktop nightly 2.0 also offers **Vehicle -> Record an unplanned repair**, available as a button in History. Enter the completed repair, its date and, optionally, the odometer, cost and notes. The record appears in history, costs and the service book without creating a recurring maintenance plan. This action does not track outstanding faults.

For faults awaiting service, desktop nightly 2.0 provides **Vehicle -> Faults and planned repairs**, also available in the vehicle detail. Enter the fault, discovery date and an optional repair date. The audit flags the repair the chosen number of days before its date (7 by default) and after it becomes overdue, without desktop notifications. You can reschedule it, record completion, or explain why it cannot be repaired. A completed repair can link to an existing history entry instead of recording the same cost twice. Recurring maintenance remains separate.

When you select **Repair completed**, you can choose work already recorded in History. Check the date, odometer and cost in the list, then review the note in the preview. Only unlinked entries for this vehicle dated on or after the discovery date are available. You can later correct the date and description in History. The repair date cannot precede the discovery date.

### Fuel And Costs

Vehimap records fuel entries, fuel location, fuel details, total price, and odometer values. It can calculate consumption, price per liter, and warn about suspicious records.

### Data Audit And Smart Advisor

The data audit finds missing or suspicious information. The smart advisor builds recommendations from existing data and helps you decide what to handle first.

### Backup And Restore

In desktop Nightly 2.0, open **File -> Data loading error details** after a loading error. Press `Ctrl+A`, then `Ctrl+C` to copy the message and path. Press `Esc` to close the window.

If the drive containing your vehicles disconnects while Vehimap is running, editing pauses. Reconnect the original drive, check the path and press `F5` to reload. Do not restore a backup just because the drive was temporarily unavailable. If a restore message asks you to restart, follow that instruction.

Data can be exported to a backup and restored later. Newer Vehimap versions use a local database and can safely migrate older data when upgrading.

If Nightly asks you to restart after a restore, **do not run the restore again**. If the disk is full, first free space outside Vehimap's data folder. Leave the entire folder intact. After restarting, check your vehicles and document attachments. To copy the message, including any paths, press Ctrl+A followed by Ctrl+C.

In the 2.0 desktop nightly, keep the suggested file extension when saving. If the destination changes during export, choose another name. Cost reports and the service book show attachment file names rather than local folder paths. Review file names and personal notes before sharing a report.

In desktop nightly 2.0, a normal restore asks for a second confirmation if the backup lacks managed attachments. The default **Cancel** option leaves your current data and files intact. If you choose **Restore incomplete backup**, Vehimap will not fill gaps from your old data. Check Audit for affected documents and `data/import-backups/` for the original files.

Give your manual backups distinct names. In `auto-backups`, names starting with `Vehimap_auto_` followed by a date and time are reserved for automatic backups. Missing attachments can temporarily increase the number of files beyond the configured limit.

If Nightly reports that it created a backup but could not save its time and location, look for the file at the path in the message. Older backups are kept. Settings may still show the previous backup.

If desktop nightly 2.0 offers **File -> Emergency restore from backup** at startup, the database could not be read. Select your latest complete `.vehimapbak` backup including managed attachments. Check the backup file and destination folder before confirming. This replaces the whole dataset rather than merging changes. After a successful restore, the original files remain in `data/import-backups/`. If the restore fails, leave the entire data folder intact and restart Vehimap.

Nightly 2.0 checks safe size limits when importing backups and vehicle packages. An oversized or unsafe archive is rejected with an explanation. Keep the original backup in that case; the limits are listed in the [import safety documentation](dotnet/docs/IMPORT-SAFETY.md).

If Vehimap closes unexpectedly during a vehicle import, restart it and check the vehicle list. Import the package again only if the new vehicle is missing. If the data check fails, leave the entire data folder intact.

### Accessibility

If Vehimap Nightly is hidden in the system tray, launch it again using the same shortcut. This brings back the running app. If an editor or confirmation dialog is open, you return directly to that dialog.

Vehimap is designed as a keyboard-first application. Important screens provide keyboard control, screen-reader-friendly labels, and separate dialogs for editing records.

Vehimap 2.0 also has an ACR-ready evidence draft in progress for future customer accessibility review. This is not a formal conformance statement yet; that requires completed manual assistive-technology validation.

## Data And Privacy

Vehimap stores data locally in the data folder of the selected installation channel. The application does not use cloud synchronization, and your vehicle records stay on your device.

When upgrading from an older version, the original data is backed up automatically and migrated to the new data set. After a verified migration, the original files are moved into a migration backup so normal work can continue with the new format.

## License

Vehimap is free software licensed under `GPL-3.0-or-later`.

Copyright: Pavel Vlček

Release packages also include information about third-party libraries in `THIRD-PARTY-NOTICES.md`.

## Support And Feedback

You can report bugs, suggestions, and feedback through [GitHub Issues](https://github.com/vlcekapps/Vehimap/issues).

If you want to thank the author, the application includes a `Thank the author` item that opens a voluntary support page.

## Developer Documentation

This file is intended for regular users. Technical information for development, builds, tests, data migration, accessibility, and localization is available in separate documentation:

- [Developer README](dotnet/README.md)
- [Development environment requirements](dotnet/docs/DEVELOPMENT.md)
- [Contributing guide](CONTRIBUTING.md)
- [Migration plan](dotnet/docs/MIGRATION.md)
- [Accessibility](dotnet/docs/ACCESSIBILITY.md)
- [Localization](dotnet/docs/I18N.md)
- [Release process](RELEASE.md)
