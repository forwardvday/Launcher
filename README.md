# Launcher

Game launcher V1.8.6 for Windows.

## Download

Download `launcher-v1.8.6.zip` from the latest release, extract it, and run `launcher.exe`.

The package contains:

- `launcher.exe` - launcher application
- `latest.json` - update manifest

## What's new in 1.8.6

Fixed:

- Updating a compatibility layer no longer falsely reports "game or compatibility layer is running". The launcher's own process is named `GTA6.exe`, and the launcher treated any `gta6` process as the game, so every update was blocked while the launcher itself was open. Its own process is now ignored when checking for a running game, while real game processes (`game_scarlett_master.exe`, `larp.exe`, `larp-*`, `darner.exe`) still block updates as before.
- Scanning no longer freezes the window. Folder scans, hotkey document reads, tool folder counting and repository comparison now run on a background thread, one scan at a time; requests that arrive during a scan are merged into one follow-up scan.
- Each build folder is scanned once per refresh instead of twice.

Updated:

- File watching ignores changes that cannot affect the scan result (files inside a layer's `cache`, `data`, `logs`, `mods`, `docs` and other skipped folders, deeper repository source folders, and the backup folder), so the launcher no longer rescans continuously while the game or a repository download writes files. Watch events are also coalesced so large bursts no longer flood the UI thread.
- A scan no longer aborts when a repository folder disappears mid-scan (for example while a package folder is being renamed or deleted).

## What's new in 1.8.5

Fixed:

- LARP 0.6.x CPU-optimized builds that run as `larp-znver5.exe`, `larp-alderlake.exe` or other `larp-*` processes are now recognized by the launch watchdog. Previously the launcher only recognized `larp.exe`, so after 10 minutes it treated the running game as a stale console and killed the whole launch tree.
- Update preflight now also recognizes `larp-*` processes, so a compatibility layer cannot be overwritten while its game is running.
- Launching with the console hidden no longer briefly flashes a minimized CMD window.

Updated:

- `Dilih-Stable` is recognized as a standalone branch, including its packages and badges.
- Chinese interface text and tool descriptions are translated more consistently.

## What's new in 1.8.4

Updated:

- LarpCity NVIDIA, AMD and Intel Arc packages are now tracked as separate variants. The launcher reads the package build manifest first, falls back to the folder name, and only offers updates from the same variant, so an AMD or Arc package cannot overwrite a NVIDIA installation, and vice versa.
- LarpCity AMD and Intel Arc builds are labelled correctly in the build list, including versions such as `AMD v1.3.1` and `ARC v1.3.1`.

Fixed:

- A LarpCity Intel Arc build is no longer marked as AMD when the package carries a stale AMD README; the build manifest is authoritative.

## What's new in 1.8.3

Updated:

- Test builds now show the exact test build number, for example `v1.3.1-rc.4`, in the build list, the update chip and the update button. The installed version reads the same suffix from the package metadata.
- Built-in Project tracking and MOD tracking entries can now be removed with the same `×` control as user-added entries, and the removal is kept after restart.
- VODKA is treated as a dual NVIDIA/AMD layer instead of AMD-only, with its fixed F5/F6/F7/F8/F9/F10 hotkey row.
- ReVIctory and ReVictory-RDNA3 executables are recognized for update checks.

Fixed:

- Version parsing accepts one-, two- and three-part versions plus rc/test suffixes, and updates write an explicit version marker so a freshly installed test build does not keep offering the same update.

## What's new in 1.8.2

Fixed:

- A game started with the console hidden could be closed about ten minutes after launch. On builds where the title runs inside the layer's own process (the LARP family), the launch watchdog never saw a separate game process and took the running game for a stale console. It now recognises the layer process, leaves a running game alone, and only cleans up a console that really has nothing running under it.
- Packages whose README opens with HTML or badge markup showed that markup as the project name and a broken badge (Thanos-Larp was one). The name and the badge initials are now cleaned, and a name that is only markup falls back to the folder name.
- In-game hotkey labels are now read from the package's own key table instead of the wording around it. Keys listed together are no longer all labelled the same action, and every key the package lists is shown, including the last of the F row.

## What's new in 1.8.1

Updated:

- The built-in in-game hotkey list for supported builds is now complete and corrected. ReVIctory, VILauncher, Mandy, sixmoon, Gimzzy and LarpCity-dilih now show the right keys.
- Hotkeys are displayed from left to right in number order, F1 through F12.
- Tools & Patches keeps tool and folder names unchanged. Only descriptions are translated, and the language follows the interface.
- Project and MOD tracking follows the interface language. Chinese stays Chinese in the Chinese launcher; Chinese text is translated only in the English launcher. Addresses are never translated.
- The update prompt now states that configuration, saves and cache are kept.

Fixed:

- Descriptions no longer stay in the wrong language after switching languages.
- The GIMZZY card now shows its actual description instead of the source line.
- The Manage button now opens one folder instead of two.
- The address field accepts any text, saves it as entered, and opens it with the default browser.
- Addresses are no longer translated when the interface language changes.
- The delete confirmation now uses the same language as the entry list.
- Hotkeys for known builds are now read from the built-in list first; builds without a built-in list still read hotkeys from their own package files.

## Features

- Detects installed builds (LARP, CNF-Larp, Gimzzy, DelusionFix and others) and shows version and flavor.
- Detects every `.cmd` and `.exe` launch entry, including `configure.cmd`; setup commands stay out of the launch-entry picker so only game launch entries are listed.
- When a build has `configure.cmd` but no valid `game-dir.txt` or `options.ini` game folder, the detail panel shows a first-run setup notice with a button to run `configure.cmd`; the notice disappears once setup is complete.
- When the game folder is already set but no DLSS, Streamline or FSR runtime is present under `bin`, a second setup notice asks you to run `configure.cmd` and install one of those components; the notice clears after installation.
- Setup commands launched from either notice always open a visible console, even when CMD hiding is enabled; hiding still applies only to normal game launch commands.
- Detects standalone `.exe` launchers placed in the build root, reads their product name and version, and supports replacing them during updates; the old executable goes to the Recycle Bin.
- Searches every matching project folder for updates, selects the highest version, and prefers the correct package type.
- Update checks compare against the installed build's actual version, not the folder name. Stable packages are preferred; if only an RC package is newer, it is offered as a test update (`测试`) instead of being hidden. For known projects, package versions are read from filenames without opening large ZIPs, so startup scans stay fast.
- Recognizes single-number build versions such as `V4` as updates, not only dotted versions like `1.2.5`.
- AMD detection works per launch entry and package: filenames, executable metadata, script contents, and README/BUILD/build-info files are checked; mixed packages are not branded AMD at build level, and AMD entries are marked individually.
- "Minimize to tray after launch" is off by default: after the game starts the launcher minimizes to the taskbar. Turn it on to hide to the tray without stealing focus.
- LARP NVIDIA, AMD and Linux packages share one badge and color; version labels show AMD or Linux.
- Local repository path is configurable in Settings; a separate repository monitor scans it with its own interval.
- Check now only reports newer packages; Update overlays the package into the current build folder, keeps `options.ini`, `game-dir.txt`, `bindings.ini` and data/cache. It never rebuilds the name as `project-version`: on an upgrade, only the digits of an existing same-format version token are raised; on a downgrade or equal version, the folder name stays exactly as the user named it.
- Before installing a compatibility-layer update, the launcher runs a preflight check for directory locks, write access, package integrity and free space. If the folder is held by a game, configure script, `cmd`/PowerShell or another process, the update stops before overwriting any file.
- Packages extracted with a nested `Larp\` directory are detected.
- Older build folders are moved to the Recycle Bin, never deleted permanently.
- Build versions are read nearest-first: package version files (`version.txt` / `版本.txt` / `BUILD.txt`), the compatibility-layer exe metadata, the exe filename, then the project/folder name. If no version is found, no version is shown. Update checks use the same installed version.
- Build subtitles show the project name, only the F-key hotkeys, and the launch mode (`seriaes X / seriaes S` or direct launch); project names are not machine-translated and fallback names omit version numbers.
- Build titles keep the raw folder or file name as a label. A folder-name version token is only raised when the actual package version is higher (an upgrade) and the token format matches; downgrades, equal versions, different formats or names without a version token are left exactly untouched. Subtitles keep the cleaned project name and F-key/launch details.
- DropItLikeItsHot (`larp-dilih`) builds are recognized as their own branch and are never matched against the LarpCity release line.
- Older or duplicate builds in the same update line stay visible in the build list. Only the highest version in that line is checked for updates, so older builds no longer show a false new-version badge.
- Menyoo DX12 is recognized as an installable tool and has its own `MOO` card. Tools placed in the `01-...` install folder are treated as installable even when their name is not in the built-in list.
- Mouse-wheel scrolling follows the list under the pointer: the build list and the Tools & Patches list scroll independently, and the page scrolls when the pointer is outside those lists. The build list keeps a stable height and scrolls when more builds are added.
- The maximize button changes to a restore icon while the window is maximized, and changes back when restored.

## Source

- `src/` - Windows host
- `ui/` - launcher interface
- `build.cmd` - local build script

## Build

Run `build.cmd`. The build output is `dist/GTA6Launcher.exe`; copy it to `launcher.exe` when publishing.