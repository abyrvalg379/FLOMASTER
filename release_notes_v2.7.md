FLOMASTER v2.7

- **Interface overhaul** — the overloaded bottom bar is gone. A compact **status bar** (both windows): a colored state dot (Ready / Launching / Scanning), clickable Theme and OCIO chips, the update indicator, the app version, and settings / log / tray icons. Long operations show inline progress — Rescan no longer freezes the window. All settings moved into a **Settings dialog** (gear or `Ctrl+,`) with six sections: General, Behaviour, Appearance, Apps & scanning, Profiles & color, Maintenance — every old checkbox found a new home, plus new ones: Start minimized, Skip version, interface scale (100/125/150%), status bar size, removable scan paths, log level, and an *Open log folder* button
- **Lists redesigned** — PROJECTS: full file names (no ellipsis), the path moved to a tooltip, extension pills, and **pinning** files to the top. Applications: the baked-arguments mode became a badge (`X MODE`), hover actions (launch / arguments / delete) and a context menu with *Arguments…*, *Open folder*, *Delete preset*. RECENT FILES: a project color dot, the type pill, the last-opened time; *Clear* asks for confirmation; the empty state offers *Open file…*
- **Profiles wizard** — an empty PROFILES section offers **Create profile…**: name, application, OCIO, optional arguments. *Save current as profile* stays as the quick path — both entry points share one save routine. One click on a profile still launches it
- **Search history** — Enter in the search box records the query; focusing the empty box drops down the last 10 queries (`Ctrl+K` focuses the box). Substring matching unchanged
- **Running instances grouped** — several instances of one DCC collapse into a single `NukeX 17.1v2 x7` chip: click to expand into individual instances, per-instance focus, graceful *Close* (groups ask for confirmation). The panel refreshes itself every 5 seconds
- **Themed tooltips and menus** — tooltips and context menus are dark, semi-transparent and rounded now (they used to be system-white). Secondary text is 18% more readable across all seven themes. The app version shows once — in the status bar
- **Settings migration** — v2.6.3 settings migrate as-is; recent files gain per-file timestamps (last opened). COLOR CONFIG labels normalized: *No OCIO*, *OCIO Config*

Smoke 21/21, unit tests 215.

Previous: [v2.6.3](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.6.3) — customizable hotkey, project browser, draggable roots
Customizable global hotkey (recorder, travels with Settings Export and sync), a built-in project folder browser ("+" in PROJECTS: drives, extension badges, file rows) and drag-and-drop root ordering with animation. Smoke 21/21, unit tests 179.
