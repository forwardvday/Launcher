# Launcher

Game launcher V1.5 for Windows.

## Download

Download `launcher-v1.5.zip` from the latest release, extract it, and run `launcher.exe`.

The package contains:

- `launcher.exe` - launcher application
- `latest.json` - update manifest

## Features

- Detects installed builds (LARP, CNF-Larp, Gimzzy, DelusionFix and others) and shows version and flavor.
- Detects standalone `.exe` launchers placed in the build root, reads their product name and version, and supports replacing them during updates; the old executable goes to the Recycle Bin.
- Searches every matching project folder for updates, selects the highest version, and prefers the correct package type.
- AMD detection works per launch entry and package: filenames, executable metadata, script contents, and README/BUILD/build-info files are checked; mixed packages are not branded AMD at build level, and AMD entries are marked individually.
- "Minimize to tray after launch" is off by default: after the game starts the launcher minimizes to the taskbar. Turn it on to hide to the tray without stealing focus.
- LARP NVIDIA, AMD and Linux packages share one badge and color; version labels show AMD or Linux.
- Local repository path is configurable in Settings; a separate repository monitor scans it with its own interval.
- Check now only reports newer packages; Update overlays the package into the current build folder, keeps `options.ini`, `game-dir.txt`, `bindings.ini` and data/cache, then renames the folder.
- Packages extracted with a nested `Larp\` directory are detected.
- Older build folders are moved to the Recycle Bin, never deleted permanently.

## Source

- `src/` - Windows host
- `ui/` - launcher interface
- `build.cmd` - local build script

## Build

Run `build.cmd`. The build output is `dist/GTA6Launcher.exe`; copy it to `launcher.exe` when publishing.