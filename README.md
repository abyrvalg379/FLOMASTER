# FLOMASTER

![FLOMASTER](docs/cover.png)

[![Release](https://img.shields.io/github/v/release/abyrvalg379/FLOMASTER)](https://github.com/abyrvalg379/FLOMASTER/releases/latest)
[![Windows](https://img.shields.io/badge/Windows-10%2F11-0078D6?logo=windows11&logoColor=white)](https://github.com/abyrvalg379/FLOMASTER#quick-start)
[![smoke](https://img.shields.io/badge/smoke-23%2F23%20passing-brightgreen)](test/smoke_flomaster.py)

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

## What's New in v2.9.8

- **OCIO compatibility check before launch** — before an app starts, the format of the selected config is compared with the OpenColorIO library that app ships with (Maya 2025 reads OCIO up to 2.3, Houdini 21.0.792 and Nuke 17.1 up to 2.4). An incompatible config shows a warning: by default the launch is cancelled, "Yes" runs once with the bundled ACES 1.2 — saved settings stay untouched. Unknown combinations are not blocked. In the CLI a refusal gives exit code 1 with a message; `--use-aces12` is the one-time consent, `--allow-incompatible-ocio` a diagnostic launch with the original config. Off switch: *Check OCIO compatibility before launch*
- **Substance Painter: Legacy → OCIO offer** — a Legacy project does not switch to OCIO through the environment variable. Opening such an .spp with a config selected, Painter asks whether to switch the project to OpenColorIO: by consent only, channels recomputed in memory, never saved automatically, "No" is the default. Off switch: *Offer switching Legacy Painter projects to OCIO*
- **Blender working-space notice** — Blender keeps the working space inside the .blend; when a scene was saved with a different Working Space, the launcher warns in the status bar and does not change the file
- **Everyday fixes** — JumpList hides unavailable projects and keeps the history (the 0x80040154 warning known since 2.9.4 is gone); Recent files show availability (✓ / Offline) and clean up lost entries after a confirmation; faster app and project search; clear launch diagnostics; the app tile shows the OCIO config it gets; Running counts working windows (NukeX no longer shows ×8 for one window); preset arguments moved to a second tile line with the full text in the tooltip; Houdini Indie `.hiplc` routing fixed
- **Reliability** — one background process tracker (process scan 7–10× faster); closing the dashboard releases its timers and subscriptions; a missing config is restored from its .bak, and an access error at load stops the start instead of resetting settings; Nuke OCIO injection is isolated per config content with atomic writes, so parallel launches do not clash; one shared launch path for Projects, Open With, Recent, Resume and the CLI (`--open`, `--launch --project`); a launch with a missing OCIO or target is blocked with a clear message instead of starting unconfigured; PowerBoost handles Windows errors and returns the original power scheme on a normal exit unless it was changed by hand; an empty Env block in an old export no longer wipes local settings; OCIO roles resolve color space names case-insensitively when unambiguous (acescg / ACEScg in Blender)
- **Verified ZIP update** — the auto-update checks the EXE, OCIO and LUT files, replaces them with a backup and rolls back on an error
- **Installer** — `install_flomaster.ps1`: staged install with SHA-256 verification; the previous version stays next to the folder as `FLOMASTER.backup-<id>`; needs 64-bit PowerShell as administrator

Smoke 23/23, unit tests 409.

### [v2.9.4](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.9.4) — new reveal animation, rounded compact widget, resizable columns
The compact strip unfolds into the dashboard through an animated window shape with live, crisp content fading in (no empty translucent panel) and folds back the same way; rounded corners on Windows 11; the dividers between the wide-dashboard columns are draggable — only the two adjacent columns change width, double-click resets, widths are remembered. Smoke 24/24, unit tests 328.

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
