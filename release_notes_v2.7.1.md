FLOMASTER v2.7.1

- **Built-in OCIO configs** — the launcher now ships with ready-made color configurations, just like Nuke ships its own: **ACES 1.3** and **ACES 2.0 Studio** (official studio configs from the Academy's [OpenColorIO-Config-ACES](https://github.com/AcademySoftwareFoundation/OpenColorIO-Config-ACES) project, BSD 3-Clause, single-file, no external LUTs). They appear in COLOR CONFIG automatically and are marked as built-in; your own configs and the default ACES 1.2 stay exactly as before. Built-ins can't be deleted and don't travel with the sync folder — every install has them
- **COLOR CONFIG reworked** — the growing chip row is now a single **Config** dropdown chip (click to switch, checkmark on the current one): the section stays compact no matter how many configs you collect. The tooltip shows the config file path, or "Built-in — ships with FLOMASTER"
- **Installer** — upgrades over a running launcher no longer skip silently: the installer closes the running instance first

Smoke 22/22 (new check: built-in configs present and valid), unit tests 215.

Previous: [v2.7](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.7) — UI overhaul: status bar, settings dialog, lists, profiles
Redesigned interface: a compact status bar and a Settings dialog (Ctrl+,), redesigned lists (full names, pinning, hover actions, project dots, timestamps), a profiles wizard and search history; running instances group into `xN` chips; themed tooltips and menus. Smoke 21/21, unit tests 215.
