# CormyrVibeWay 1.14.6 · Atlas

[![Download EXE](previews/download-exe.svg)](https://github.com/NkoDND/CormyrVibeWay/releases/latest/download/CormyrVibeWay.exe) [![Download ZIP](previews/download-zip.svg)](https://github.com/NkoDND/CormyrVibeWay/releases/latest/download/CormyrVibeWay.zip) [![Instructions in English and Russian](previews/instructions.svg)](INSTRUCTIONS.txt)

**Windows x64** · .NET Framework 4.8 or 4.8.1 · English / Русский · [Release history](https://github.com/NkoDND/CormyrVibeWay/releases)

CormyrVibeWay is a map overlay for Neverwinter Nights: Enhanced Edition on Cormyrean Prophecies. It shows party locations, routes, boss timers and shared pings.

Download the **EXE** to run the app directly, or get the **ZIP** for the app, bilingual guide and license notice. Exit any previous version from the tray, start `CormyrVibeWay.exe` and press **Ctrl+M** in the game to open the map.

**По-русски** · Скачай **EXE** для запуска или **ZIP** с инструкцией. Закрой предыдущую версию через значок компаса в трее, запусти `CormyrVibeWay.exe` и нажми **Ctrl+M** в игре. [Подробная инструкция](INSTRUCTIONS.txt)

## Using the map

The compass in the upper left brings your character back into view. Open **Navigation** and choose categories to browse the filtered **List** directly. Ctrl+click a result to preview it while keeping your route. Turn on **Keep others bright** to preserve the brightness of unselected areas and roads.

To refresh boss timers, select a boss category in **Navigation**, open **List** and click **Timers** or the refresh label beside it. The overlay brings the linked NWN window forward and requests `!boss`. Missing statuses in a partial reply appear as dashes.

Up to two shortcuts appear below the destination when additional travel options would save steps. Click to switch routes without changing your preferences. Check your inventory before choosing a potion. The overlay moves out of the way of NPC conversations. Change the typeface and map label size from the tray menu.

Click **Steps** beside **Full route** to hide or show the list of areas along the route. Hiding the list gives the map more room in the same window. The destination, directions and route choices stay active. The app remembers your preference when you switch routes and after a restart.

Right-click the tray compass and choose **Interface scale → 150%** to match the controls in the route preview. **Automatic** keeps the original sizing. The corner grip resizes the window, while the wheel controls map zoom.

[Route](previews/route.png) · [Route without dimming](previews/dragon-keep.png) · [Route options](previews/variants.png) · [Hidden steps](previews/steps-hidden.png) · [Interface scale](previews/scale-menu.png) · [Navigation](previews/filters.png) · [Boss timers](previews/timers.png) · [Language selection](previews/welcome.png)

## Build it yourself

Use 64-bit Windows with .NET Framework 4.8 or 4.8.1. The supported NWN:EE build is **89.8193.37-17 [26c6e573]**. Building the app does not require the game.

1. Extract the source archive into a new folder. Review [build.ps1](build.ps1), [pack-resources.ps1](pack-resources.ps1) and [package.ps1](package.ps1).
2. Open PowerShell in that folder and run `.\build.ps1`. It uses the .NET Framework C# compiler already on Windows, embeds the map and icon, then creates the distribution ZIP. No package downloads are required.
3. The executable is in `dist\CormyrVibeWay\CormyrVibeWay.exe`. The archive is `CormyrVibeWay.zip`. Building does not start the app.

Use `.\build.ps1 -Separate` to keep previous releases. This writes the app and ZIP to a versioned folder under `dist`. The build packs the map and icon losslessly. If 7-Zip is installed in its default location, the separate build uses it for the ZIP. Otherwise it uses .NET compression.

## UI checks

Run `./test-ui.ps1` from PowerShell on Windows to exercise both languages, zoom and recentering, filtered navigation, NPC dialog placement, route switching, timer selection, search previews and empty results. The test executable renders the WinForms controls off screen using sample data. See `bin/screens` for screenshots. No NWN session is required.

The checks also compare partial repaints with full frames after moving the pointer, scrolling, panning, zooming and updating timers at different scales. Run `.\benchmark.ps1` for offscreen timings and managed allocations per operation. Pass `-Baseline <path-to-1.14.1-source>` to measure both versions on the same machine. The benchmark uses each version's original repaint logic. It reports the median of seven runs after warmup and writes its results to `bin`.

## What the app accesses

- [Party.cs](Party.cs) verifies the game build and reads the local NWN process to locate the current area, party members, UI panels and other game data. It opens a query/read handle. The overlay uses separate windows.
- [Portraits.cs](Portraits.cs) checks the game's command line for a custom profile folder and reads portrait assets from game files and local overrides.
- [BossTimers.cs](BossTimers.cs), [MapEvents.cs](MapEvents.cs) and [Pvp.cs](Pvp.cs) read in-game chat panels for timers, shared pings and PvP notifications. Clicking **Timers** requests `!boss` in the active game. [PartyPoints.cs](PartyPoints.cs) shares pings via visible `[CC]` messages in party chat. These actions communicate through the game.
- [Leadership.cs](Leadership.cs) uses the NWN Player List to request a real leadership transfer when you Ctrl-double-click a party portrait. [MapHotkey.cs](MapHotkey.cs) handles the map shortcut.
- Preferences are saved in `%LOCALAPPDATA%\NwnPartyLabels`. They include character names and selected factions. Chat messages and boss timers stay in memory. The app has no separate telemetry or update service.

Check server rules before playing with an overlay.

## Original release comparison

`Compare-Release.ps1` is pinned to the original 1.12.1 source and binary layout. The Atlas UI changes the executable and its resources. Use the [original 1.12.1 source](https://github.com/NkoDND/CormyrVibeWay/tree/9d75fe41738444c106d22d2ba5b27e6f69f6e3ab) for the historical comparison below.

The original 1.12.1 EXE has SHA-256 `CD3CF21DFEDA92679E8B25C5D007FC88B23498CE965589214335D6D9B19040D1`. The original compiler was Framework64 csc.exe 4.8.9232.0. Rebuilding can change the timestamp and the module identifier, so the rebuilt file can have a different hash.

After building, review [Compare-Release.ps1](Compare-Release.ps1). Replace the sample path below with the location of the downloaded EXE.

```powershell
.\Compare-Release.ps1 -ReleaseExe 'C:\Downloads\CormyrVibeWay\CormyrVibeWay.exe'
```

The optional comparison reads both files without starting them. It checks the original hash and compares all bytes except the PE timestamp and the two copies of the module ID. It is specific to this release. A different compiler may produce a different layout. A match does not establish that the source is safe. Review the code or build your own copy.

## Credits

- Map data adapted from *Cormyrean Prophecies Map* by ud4ever, 2025-12-29. The build embeds [Cormyr.tsv](Cormyr.tsv).
- Boss locations from the [Cormyr wiki](https://cormyr.ru/wiki/Bosses) and in-game names.
- Client layout information draws on [NWNCX:EE](https://github.com/nwncxee/cx/tree/bd0427f5c5c2fdb7e6eaea9ab3b48c706598af8a). [CX-MIT.txt](CX-MIT.txt) contains the third-party notice for that component.
