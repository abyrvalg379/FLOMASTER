# FLOMASTER

![FLOMASTER](docs/cover.png)

[![Release](https://img.shields.io/github/v/release/abyrvalg379/FLOMASTER)](https://github.com/abyrvalg379/FLOMASTER/releases/latest)
[![Windows](https://img.shields.io/badge/Windows-10%2F11-0078D6?logo=windows11&logoColor=white)](https://github.com/abyrvalg379/FLOMASTER#quick-start)
[![smoke](https://img.shields.io/badge/smoke-24%2F24%20passing-brightgreen)](test/smoke_flomaster.py)

**OCIO Launcher** — a unified launch point for DCC applications with ACES color management — ACES 1.2 by default, plus built-in ACES 1.3 / 2.0 Studio configs.

**Demo:** [FLOMASTER_demo.mp4](https://github.com/abyrvalg379/FLOMASTER/releases/download/v2.9.3/FLOMASTER_demo.mp4) — launcher overview: app grid, recent files, OCIO config switch and a session in Substance Painter (80 s).

[![FLOMASTER demo](docs/demo.gif)](https://github.com/abyrvalg379/FLOMASTER/releases/download/v2.9.3/FLOMASTER_demo.mp4)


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

---

## What's New in v2.9.4

- **New expand/collapse animation** — the compact strip unfolds into the dashboard through an animated window shape with live, crisp content fading in along the way (no empty translucent panel), and folds back the same way; the compact widget gets rounded corners on Windows 11
- **Resizable dashboard columns** — drag the dividers between the three wide-dashboard columns: only the two adjacent columns change width; double-click a divider to reset; widths are remembered in settings

Smoke 24/24, unit tests 328.

### [v2.9.3](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.9.3) — keyboard guard scope fix
"All launcher apps" now watches exactly the applications configured in the launcher (Blender, Nuke, Substance Painter, ...) plus the classic Houdini/Maya list — not every window on the system. Smoke 24/24, unit tests 324.

Previous releases: [GitHub Releases](https://github.com/abyrvalg379/FLOMASTER/releases).

## Command Line

Launch without the window — profiles resolve to an app + OCIO config + arguments, so batch files and farms get the same environment as a manual launch:

```
FLOMASTER.exe --list-profiles
FLOMASTER.exe --open <project-file>
FLOMASTER.exe --launch "Project A" 
FLOMASTER.exe --launch "Project A" --project "E:\shows\A\shot_042.blend"
```

`--open` opens a project file directly — the same pipeline as a click in PROJECTS (routing, per-project OCIO/env). `--project` appends the file to the profile arguments (or substitutes a `{file}` placeholder if the profile has one). Exit codes: `0` launched, `2` profile/preset/file not found, `1` launch error — script-friendly.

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

### Projects
Project roots with their file lists: a click opens the file in the right application with the right OCIO; the built-in folder browser ("+") finds new projects.

### Profiles
Saved launch setups (application + OCIO + arguments + env) — one click launches the whole task environment.

### OCIO Roles
Per-role colorspace picker: a drawer with a family-grouped tree and search; Reset returns the config values.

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
- **Theme** — color theme select (plus a visual editor for your own theme)
- **Start with Windows / with dashboard** — startup behavior
- **Always on top** — strip and dashboard above other windows
- **Smooth animation** — enable/disable panel animation
- **Default OCIO** — default config for tray launches
- **Keyboard guard** — auto English layout and NumLock on focus (all launcher apps or Houdini/Maya only)
- **Explorer integration** — "Open in FLOMASTER" in the file context menu
- **Preflight / PowerBoost** — pre-launch checks and a High Performance power plan while DCC runs
- **Nuke OCIO injection** — config into Nuke native color management (env-lock fallback)
- **Scan paths** — custom folders for auto-scan
- **Shortcuts / SYNC** — Start Menu & desktop shortcuts, settings export/import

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
├── install_flomaster.ps1     ← Installer (copies to Program Files)
├── flomaster.ico             ← Icon
└── ocio/                     ← Color configs
    ├── config.ocio           ← ACES 1.2 (default)
    ├── configs/              ← Built-in ACES 1.3 / 2.0 Studio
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
| Nuke | Native — config injected into Nuke color management (env-lock fallback in Settings) |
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
