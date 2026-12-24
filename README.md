# Command Palette for TickTick

A [PowerToys Command Palette](https://learn.microsoft.com/windows/powertoys/command-palette/overview) extension for TickTick: a focus timer and capture shortcuts in the Dock, and the same actions as commands you can type into Command Palette.

**[Get it from the Microsoft Store](https://apps.microsoft.com/detail/9N83VLH46JHB)**

Version 1.1.1.0. See [CHANGELOG.md](CHANGELOG.md).

Copyright (C) 2026 Mihir Gohad. Free software under the [GNU GPL v3](LICENSE): you may use and modify it, but you must keep the copyright notice and share your changes under the same licence.

## The Dock band: Focus Bar for TickTick

From left to right:

| Button | What it does |
|---|---|
| Quick add | Opens TickTick's quick add (sends Shift+Alt+A) |
| Play / stop | Starts or ends a focus session |
| Time | Shows `Focus` when idle. While running, click it to edit the focus note |
| Stopwatch / Pomodoro | Picks the mode. Locked while a session runs |
| Dot | Sync status. Click to retry |
| Quick note | Opens quick add with your chosen list selected (`Inbox` by default). Right-click it to pick another list |
| Sticky note | Opens a new TickTick sticky note (sends Shift+Alt+S) |
| Brain dump | Same as quick note, but saves to its own list (`Inbox` by default). Right-click it to pick another list |

It follows the Windows light and dark theme.

## Commands

The same actions can be typed into Command Palette:

- Start pomo
- Start stopwatch
- Stop focus
- Quick add
- Add note
- Open sticky note
- Brain dump
- Sync focus sessions

## Requirements

- Windows 11 with PowerToys, with Command Palette and its Dock turned on
- To build from source: .NET 10 SDK, Visual Studio 2026 (.NET desktop and WinUI workloads) and the Windows 11 SDK 10.0.26100
- To build from source: Developer Mode turned on (Windows Settings), so the unsigned package can be registered
- The TickTick desktop app, running, with the global shortcuts Shift+Alt+A (quick add) and Shift+Alt+S (sticky note)
- A TickTick API token, to upload focus sessions and load your lists (see **Connect your TickTick account**)

## Install

### From the Microsoft Store

1. Install [Command Palette for TickTick](https://apps.microsoft.com/detail/9N83VLH46JHB). To open it straight in the Store app, run `start ms-windows-store://pdp/?productid=9N83VLH46JHB`.
2. In Command Palette run **Reload**, then edit the Dock and add **Focus Bar for TickTick** (the centre section suits it).
3. Connect your account (see **Connect your TickTick account**).

The Store keeps it up to date.

### From source

Download or clone this repository, then run these in PowerShell from its root folder. Uninstall the Store version first, as both use the same package name.

1. Build:

   ```powershell
   dotnet build src\CommandPaletteForTickTick -c Debug -p:Platform=x64
   ```

2. Register the package with Windows:

   ```powershell
   Add-AppxPackage -Register "src\CommandPaletteForTickTick\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64\AppxManifest.xml"
   ```

3. In Command Palette run **Reload**, then edit the Dock and add **Focus Bar for TickTick** (the centre section suits it).
4. Connect your account (next section).

Command Palette starts the extension itself. It runs from the build folder, so leave the repository where it is.

## Connect your TickTick account

The extension uploads sessions with your personal TickTick API token. There is nothing to register and no password is shared.

1. In TickTick on the web, open **Settings > Account > API Token** and copy the token. The **Get token** button on the extension's settings page takes you there.
2. In Command Palette open **Settings > Extensions > Command Palette for TickTick** and paste it into **TickTick API token**.
3. Right-click the quick note button. If your lists appear, the token works.

The token is stored in `settings.json` in the data folder and is only sent to `api.ticktick.com`. See [PRIVACY.md](PRIVACY.md).

## Quick note list

The quick note button opens TickTick's quick add and types `^<list name>` plus Enter to pick the list. It starts on `Inbox`.

To change the list, right-click the button. The menu shows Inbox first, then your TickTick lists in alphabetical order. They are loaded when the extension starts; choose **Refresh lists** after adding or renaming one. The list you pick is saved. Emoji in a list name are left out of what gets typed. You can also pick it from the **Quick note list** drop-down on the settings page, where **Refresh lists** saves the form and reloads it.

## Brain dump list

The brain dump button works like the quick note button but saves to its own list, `Inbox` by default. Right-click it to pick a list, or use the **Brain dump list** drop-down on the settings page.

## Update a source build

Command Palette keeps the running extension's files locked, so stop it before building.

```powershell
Stop-Process -Name CommandPaletteForTickTick
dotnet build src\CommandPaletteForTickTick -c Debug -p:Platform=x64
```

Then run **Reload**. If `Package.appxmanifest` changed (including the version number), register again (step 2) first.

## Uninstall

```powershell
Get-AppxPackage -Name MihirGohad.CommandPaletteforTickTick | Remove-AppxPackage
```

Uninstalling also removes your settings and focus log. Copy the data folder first if you want to keep them.

## How sessions work

- **Stopwatch** counts up (`mm:ss`, then `hh:mm:ss`).
- **Pomodoro** counts down. By default: 25 minutes focus, 5 minute break, and a 15 minute break after every fourth pomodoro. Change these under **Pomodoro Options** on the settings page; a running session keeps the values it started with. Breaks and the next pomodoro start by themselves until you press stop. There is no pause.
- **Focus note:** a small window opens when you start. Enter saves, Shift+Enter adds a line, and it also saves on Esc or when you click elsewhere.
- **Saving:** pressing stop uploads one record to TickTick, from when you pressed play to when you pressed stop. Sessions under 5 minutes are discarded.
- **Sleep, shutdown, restart or crash:** the session ends at the last moment the extension was running, `LAPTOP CLOSED` is added to the note, and it uploads later. Reloading or rebuilding during a session does the same.

## Sync and data

| Dot | Meaning |
|---|---|
| Green | Nothing is waiting to upload |
| Fading black or white | A session is running |
| Red | One or more sessions have not uploaded. Click to retry |

The data folder is `%LOCALAPPDATA%\Packages\MihirGohad.CommandPaletteforTickTick_...\LocalState`. Every saved session is kept there in `focus_log.json` with its sync state and, if it failed, the error. `running.json` holds the session in progress.

The token comes from the settings page and is only sent to `api.ticktick.com`.

## Troubleshooting

| Problem | Try |
|---|---|
| The band is not in the Dock's add list | Run **Reload** again. Check it is not already pinned |
| Build fails because a file is in use | `Stop-Process -Name CommandPaletteForTickTick` |
| Dot stays red | Check the token is set, then read the `Error` field in `focus_log.json` in the data folder |
| Right-click shows only `Inbox` | Check the token, then choose **Refresh lists** |
| Quick add, note or sticky do nothing | Check TickTick is running and its global shortcuts match |

## Project layout

```
src\CommandPaletteForTickTick\
  Dock\      the band, the palette commands, the note window, the fixed-width time item
  Timer\     stopwatch and pomodoro timing
  Storage\   session log and settings page
  Sync\      TickTick upload and lists, token and data folder
  Input\     keyboard shortcuts and clipboard
icons\       app logo (PNG sizes and SVG) and the button icons
```

## Versioning

Versions are `v.x.y.z`:

- `v`: major update
- `x`: an existing feature updated or polished
- `y`: bug fixes
- `z`: always `0`, as the Microsoft Store requires

For a release, update `<Version>` in `CommandPaletteForTickTick.csproj`, `Version` in `Package.appxmanifest`, the version at the top of this file, and `CHANGELOG.md`.

## Icon credits

The stopwatch, quick add, quick note, sticky note and brain dump icons come from Microsoft's [Fluent UI System Icons](https://github.com/microsoft/fluentui-system-icons) (MIT licensed), with colours and cropping changed. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). The app logo is original artwork made for this project.

Command Palette for TickTick is an independent project. It is not affiliated with, endorsed by or sponsored by TickTick or Appest Limited. "TickTick" is their trademark.
