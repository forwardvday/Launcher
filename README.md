# Launcher

Game launcher V1.4 for Windows.

## Download

Download `launcher-v1.4.zip` from the latest release, extract it, and run `launcher.exe`.

The package contains:

- `launcher.exe` - launcher application
- `latest.json` - update manifest

## Features

- Detects installed builds (LARP, CNF-Larp, Gimzzy, DelusionFix and others) and shows version and flavor.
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