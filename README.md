# CormyrVibeWay 1.12.1

A Windows map overlay for Neverwinter Nights: Enhanced Edition on Cormyrean Prophecies. It shows party locations, routes, boss timers and shared pings. [Instructions in English and Russian](INSTRUCTIONS.txt) cover installation, controls and configuration.

## Build it yourself

Use 64-bit Windows with .NET Framework 4.8 or 4.8.1. The supported NWN:EE build is **89.8193.37-17 [26c6e573]**. Building the app does not require the game.

1. Extract the source archive into a new folder. Review [build.ps1](build.ps1) and [package.ps1](package.ps1).
2. Open PowerShell in that folder and run `.\build.ps1`. It uses the .NET Framework C# compiler already on Windows, embeds the map and icon, then creates the distribution ZIP. No package downloads are required.
3. The executable is in `dist\CormyrVibeWay\CormyrVibeWay.exe`. The archive is `CormyrVibeWay.zip`. Building does not start the app.

## What the app accesses

- [Party.cs](Party.cs) verifies the game build and reads the local NWN process to locate the current area, party members, UI panels and other game data. It opens a query/read handle. The overlay uses separate windows.
- [Portraits.cs](Portraits.cs) checks the game's command line for a custom profile folder and reads portrait assets from game files and local overrides.
- [BossTimers.cs](BossTimers.cs), [MapEvents.cs](MapEvents.cs) and [Pvp.cs](Pvp.cs) read in-game chat panels for timers, shared pings and PvP notifications. Clicking **Timers** requests `!boss` in the active game. [PartyPoints.cs](PartyPoints.cs) shares pings via visible `[CC]` messages in party chat. These actions communicate through the game.
- [Leadership.cs](Leadership.cs) uses the NWN Player List to request a real leadership transfer when you Ctrl-double-click a party portrait. [MapHotkey.cs](MapHotkey.cs) handles the map shortcut.
- Preferences are saved in `%LOCALAPPDATA%\NwnPartyLabels`. They include character names and selected factions. Chat messages and boss timers stay in memory. The app has no separate telemetry or update service.

Check server rules before playing with an overlay.

## Compare a local build with the original release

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
