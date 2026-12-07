# FLOMASTER

![FLOMASTER](docs/cover.png)

[![Release](https://img.shields.io/github/v/release/abyrvalg379/FLOMASTER)](https://github.com/abyrvalg379/FLOMASTER/releases/latest)
[![Windows](https://img.shields.io/badge/Windows-10%2F11-0078D6?logo=windows11&logoColor=white)](https://github.com/abyrvalg379/FLOMASTER#quick-start)
[![smoke](https://img.shields.io/badge/smoke-22%2F22%20passing-brightgreen)](test/smoke_flomaster.py)

**OCIO Launcher** — a unified launch point for DCC applications with custom ACES 1.2 color space support.

*Документация на русском: [README.ru.md](README.ru.md)*

---

## Quick Start

1. Download the latest release from [Releases](https://github.com/abyrvalg379/FLOMASTER/releases/latest)
2. Extract the archive
3. Run `FLOMASTER.exe`
4. The launcher will automatically find installed DCC applications

### Requirements

- Windows 10/11
- .NET 8 Desktop Runtime (bundled in the self-contained build — no installation needed)

---

## Screenshots

![Role picker](docs/screenshot_roles.jpg)

| | |
|:---:|:---:|
| ![Main window](docs/screenshot_main.jpg) | ![Settings](docs/screenshot_settings.jpg) |

![Log window](docs/screenshot_log.jpg)

---

## What's New in v2.9.2

- **Smooth form animation** — the expand button unfolds the compact strip into the dashboard and collapse folds it back as a steady, even "open": the UI hides while moving, the panel glides translucent and the tiles snap in one frame at the stop — no shaking edges, no flickering tiles. The Launcher animation toggle restores the instant switch
- **Manual edge resize is back** — the window can be dragged by its edges and corners again; the UI hides during the drag, the layout refreshes at release and the size is remembered
- **The expand button stays put** — expand/collapse lives in one fixed spot at the top right, so you can keep clicking the same place after every toggle
- **Keyboard guard for all software** — the auto-English-layout and NumLock guard can now cover every application (new "All applications (not only DCC)" setting), not only Houdini/Maya — hotkeys stay on the same physical keys everywhere
- **Fixed: projects wiped by old versions** — an older FLOMASTER build could declare the config corrupt (the recent-files format) and reset it; the config is now written in a format old builds understand, so projects and settings survive
- **Fixed: invisible cursor** in the launcher windows
- **Fixed: right-edge jitter** during the form transition (DWM compositing)
- **Fixed: keyboard guard not updating** on deploy (file-lock race)
- Faster expansion (~230 ms)

Smoke 24/24, unit tests 321.

### [v2.9.1](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.9.1) — named OCIO config in Nuke, LUT path fix
The injected Nuke config got a readable name in Project Settings (e.g. `…/nuke/configs/ACES 1.2.ocio`) and LUT-based colorspaces now work from variants and config copies (`search_path` is absolutized). Smoke 24/24, unit tests 317.

### [v2.9](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.9) — Nuke OCIO integration, Explorer & jumplist, power plan
Nuke gets the config injected into its own color management (switchable inside the session, no env lock), files open from the Explorer context menu and `--open`, the taskbar jump list, NumLock in DCC, preflight checks, a High Performance power plan while DCC runs and self-healing Blender role defaults. Smoke 24/24, unit tests 312.

### [v2.8](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.8) — project/shot context, env tables, custom theme editor
Project roots can carry their own environment (Env… with `%PROJECT_ROOT%`/`%FILE%`/`%FILE_DIR%` tokens), profiles got env tables with `.env` import, the custom theme has a visual editor, built-in ACES configs can be the default, PROJECTS rows have context menus and the config store became durable (atomic saves, `.bak` recovery). Smoke 24/24, unit tests 273.

### [v2.7.2](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.7.2) — compact widget, slide transitions, search & chips
The launcher became a compact strip at the right screen edge that slides out into the full dashboard and back (two fixed forms, no edge-resize); search with running-app chips, version groups in PROJECTS with a Resume chip, per-profile env vars, per-project OCIO and an adaptive dashboard. Smoke 24/24, unit tests 254.

### [v2.7.1](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.7.1) — built-in OCIO configs (ACES 1.3, ACES 2.0 Studio)
The launcher ships with ready-made color configurations like Nuke does (official Academy studio configs, BSD 3-Clause) and COLOR CONFIG became a single dropdown chip. Smoke 22/22, unit tests 215.

### [v2.7](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.7) — UI overhaul: status bar, settings dialog, lists, profiles
Redesigned interface: a compact status bar and a Settings dialog (Ctrl+,), redesigned lists (full names, pinning, hover actions, project dots, timestamps), a profiles wizard and search history; running instances group into `xN` chips; themed tooltips and menus. Smoke 21/21, unit tests 215.

### [v2.6.3](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.6.3) — customizable hotkey, project browser, draggable roots
Customizable global hotkey (recorder, travels with Settings Export and sync), a built-in project folder browser ("+" in PROJECTS: drives, extension badges, file rows) and drag-and-drop root ordering with animation. Smoke 21/21, unit tests 179.

### [v2.6.2](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.6.2) — auto EN keyboard layout
Auto English keyboard layout for Houdini and Maya (hotkeys die in a non-Latin layout): an embedded background guard switches the layout on entering the DCC, Alt+Shift inside still works. Off by default; travels with Settings Export.
### [v2.6.1](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.6.1) — NukeX, per-preset args, Nuke fixes

- **NukeX support** — since Nuke 16, Nuke, NukeX and Studio ship as a single binary, so scanners that look for a separate NukeX executable find nothing. The auto-scan now adds a second **NukeX** tile that launches the same exe with `--nukex` and carries the native NukeX icon (exactly how Foundry's own desktop shortcut works). Legacy (≤ Nuke 15) NukeX installs are detected by their own executable
- **Per-preset launch arguments** — a preset can carry baked arguments; they always run ahead of your own — on tiles, quick commands, file routing, `--launch` from the command line and shortcuts created by FLOMASTER. Profiles keep storing only your arguments. Baked args are visible right on the tile subtitle (`Nuke17.1.exe · --nukex`), so lookalike tiles stay tellable and searchable
- **Nuke fixes** — the render-range quick command actually renders now (`-x "file" -F 1-100`), the app tile explains the one-time Project Settings → Color → OCIO switch in its tooltip, and the scanned tile is named "Nuke 17.1v2" instead of the stuttering "Nuke Nuke17.1v2"

Manuals (RU + EN, DOCX/PDF) are attached below. Smoke 22/22, unit tests 140.

### [v2.6.0](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.6.0) — no-OCIO launches, sync folder, update banner with release notes
Launch without OCIO (NO OCIO chip), a sync folder for settings, an upgraded update banner with a release-notes panel, dashboard ↔ widget switching, app sort cycling and animated drawers.

### [v2.5.8](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.5.8) — sorted projects, update banner
Project list sorting (A-Z / Date / Apps) and an explicit update-ready banner in both windows.

### [v2.5.7](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.5.7) — updates ship the config
Auto-updates download the full package (exe + OCIO config), Painter project defaults follow a fixed regulation, config paths can no longer go stale.

### [v2.5.6](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.5.6) — self-healing
No hidden admin launches after updates; lost OCIO config paths repair themselves on startup.

### [v2.5.5](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.5.5) — dashboard era
The dashboard became the full launcher UI: role picker and log drawers, per-tile quick launch commands, running-app chips, keyboard navigation, cleaner scanner, compact 2×N tile grid.

### [v2.5](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.5) — fullscreen dashboard
Fullscreen overlay dashboard (`Ctrl+Alt+F`): color config chips, application tiles with real exe icons, projects, profiles, OCIO roles, recent files and quick settings — over everything, draggable between monitors. Project file routing (.spp to Painter, .blend to Blender, .hip to Houdini). PerMonitorV2.

### [v2.4.2](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.4.2) — project file routing
An .spp opens in Substance Painter, a .blend in Blender, a .hip in Houdini — regardless of the selected app. Works in the Projects panel, Recent and drag & drop.

### [v2.4.1](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.4.1) — command line + multi-machine
- **Command line** — `--launch "Profile" [--project file]` and `--list-profiles`: headless, exit codes, same environment as a manual launch
- **Multi-machine** — export/import settings as a file; preset discovery scans the registry and Epic manifests
- **Global hotkey, themed title bar, Projects panel** — point it at project folders and open files without Explorer

### [v2.3.5](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.3.5) — Projects panel prototype + recent files fix
First take of the project browser; recent files click repaired.

### [v2.3.4](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.3.4) — launch profiles
Named app + OCIO + arguments snapshots with tray quick-launch; panels reordered.

### [v2.3.3](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.3.3) — OCIO role picker + auto-update
Per-preset role overrides with a family-grouped picker; auto-update check on start. Original config untouched.

### [v2.3.2](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.3.2) — OCIO config validation
Key roles shown and validated per config — warnings right in the UI and the log.

### [v2.3.1](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.3.1) — tray fixes
Tray menu updates with presets; missing exes warn instead of doing nothing.

### [v2.3](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.3) — pipeline-correct defaults
Explicit ACES roles in the bundled config: 8-bit images load as `raw`, float (EXR) as `acescg`.

<details>
<summary><b>What's New in v2.2</b></summary>

- **7 color themes** — Houdini and Nuke colors sampled from the real application UIs
- **Fully themed interface** — checkboxes, scrollbars and dropdown popups follow the selected theme, rounded corners everywhere
- **Smooth panel animation** — native WPF animation with easing (toggleable in Settings)
- **Extended drag & drop** — `.mb`, `.hipl`, `.hipnc` added
- **Window opens in the top-right corner** of the screen
- MVVM architecture under the hood

</details>

---

## Command Line

Launch without the window — profiles resolve to an app + OCIO config + arguments, so batch files and farms get the same environment as a manual launch:

```
FLOMASTER.exe --list-profiles
FLOMASTER.exe --launch "Project A" 
FLOMASTER.exe --launch "Project A" --project "E:\shows\A\shot_042.blend"
```

`--project` appends the file to the profile arguments (or substitutes a `{file}` placeholder if the profile has one). Exit codes: `0` launched, `2` profile/preset/file not found, `1` launch error — script-friendly.

---

## Features

### DCC Color Themes
7 color schemes inspired by the software they represent:

| Theme | Accent | Base |
|-------|--------|------|
| **Blender** | Orange | Dark graphite |
| **Maya** | Cyan | Blue-gray |
| **Houdini** | Red-orange | Dark, sampled from Houdini UI |
| **Nuke** | Light gray | Graphite — monochrome, like Nuke itself |
| **DaVinci** | Pink-red | Purple-navy |
| **Unreal** | Blue | Cool graphite |
| **Substance** | Green | Black |

Every control follows the theme: buttons, checkboxes, the scrollbar, dropdown menus and the launch button hover state.

### Auto-Scan
Finds: Blender, K-Cycles, Maya, Houdini, Nuke, DaVinci Resolve, Unreal Engine, Substance Painter. Custom scan paths can be added in Settings.

### Quick Commands
Expandable menu with launch arguments for each application.

### Recent Files
Recently opened files: `.blend`, `.spp`, `.ma`, `.mb`, `.hip`, `.hipl`, `.hipnc`, `.nk`

### Drag & Drop
- `.exe` → create a preset (name is asked)
- Project file → open in the selected application with OCIO applied

### Context Menu
Right-click files → "Open in FLOMASTER"

### System Tray
Minimizes to tray, quick launch with the default OCIO config.

### Logging
All launches are logged with timestamps, user, application, OCIO config and exit codes. View logs via the Log button.

### Settings
- **Theme** — color theme select
- **Start with Windows** — auto-start minimized to tray
- **Always on top** — window above all others
- **Smooth animation** — enable/disable panel animation
- **Default OCIO** — default config for tray launches
- **Scan paths** — custom folders for auto-scan
- **Shortcuts** — Start Menu and desktop shortcuts

---

## Structure

```
FLOMASTER/
├── FLOMASTER.exe             ← Application (self-contained)
├── flomaster.ico             ← Icon
├── flomaster_logo.png        ← Logo
├── LICENSE.txt               ← MIT License
├── README.md                 ← This file
├── README.ru.md              ← Russian README
└── ocio/                     ← ACES 1.2 config
    ├── config.ocio
    └── luts/
```

User data (auto-created in `%APPDATA%\FLOMASTER\`):
```
├── launcher_config.json      ← Settings
└── flomaster.log             ← Launch log
```

---

## OCIO Support

| Application | Support |
|-------------|---------|
| Blender | Native (OCIO env variable) |
| Maya | Native (OCIO env variable) |
| Houdini | Native (OCIO env variable) |
| Nuke | Native (OCIO env variable) |
| DaVinci Resolve | Native (OCIO env variable) |
| Substance Painter | Native (OCIO env variable) |
| Unreal Engine | Via `-ocio=` argument (does not read the env variable) |

---

## Build from Source

```bash
cd FLOMASTER_CS
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

Requires the .NET 8 SDK. Output: a single ~155 MB self-contained executable.

---

## License

MIT License — see [LICENSE.txt](LICENSE.txt). Third-party attributions: [NOTICE.md](NOTICE.md)

OCIO config — Academy of Motion Picture Arts and Sciences license. See ocio/LICENSE.md for details.

---

## Related Tools

| Tool | Description |
|------|-------------|
| [STUKACH](https://github.com/abyrvalg379/STUKACH) | Pipeline asset validator for Blender |
| [LAMPOCHKA](https://github.com/abyrvalg379/LAMPOCHKA) | Scene light manager |
| [Switch_UDIM](https://github.com/abyrvalg379/Switch_UDIM) | Single ↔ UDIM texture switcher |
| [FILTER](https://github.com/abyrvalg379/FILTER) | Toggle visibility/selection by type, name, collection + bulk modifier management (apply, remove, diff) |
| [KARUSELKA](https://github.com/abyrvalg379/karuselka) | Fast camera turntable rig: orbit or object spin |

## Credits

Built-in OCIO configs (**ACES 1.3**, **ACES 2.0 Studio**) are distributed with FLOMASTER from
[AcademySoftwareFoundation/OpenColorIO-Config-ACES](https://github.com/AcademySoftwareFoundation/OpenColorIO-Config-ACES) —
BSD 3-Clause License, © Contributors to the OpenColorIO Project. The configs ship unmodified alongside the default
`config.ocio`; the default stays ACES 1.2-based as before.
