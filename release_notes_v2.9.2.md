- **Smooth form animation** — the expand button unfolds the compact strip into the dashboard and collapse folds it back as a steady, even "open": the UI hides while moving, the panel glides translucent and the tiles snap in one frame at the stop — no shaking edges, no flickering tiles. The Launcher animation toggle restores the instant switch
- **Manual edge resize is back** — the window can be dragged by its edges and corners again; the UI hides during the drag, the layout refreshes at release and the size is remembered
- **The expand button stays put** — expand/collapse lives in one fixed spot at the top right, so you can keep clicking the same place after every toggle
- **Keyboard guard for all launcher apps** — the auto-English-layout and NumLock guard can now cover every application configured in the launcher (Blender, Nuke, Substance Painter, ...), not only Houdini/Maya (new "All launcher apps" setting) — hotkeys stay on the same physical keys in all of them
- **Fixed: projects wiped by old versions** — an older FLOMASTER build could declare the config corrupt (the recent-files format) and reset it; the config is now written in a format old builds understand, so projects and settings survive
- **Fixed: invisible cursor** in the launcher windows
- **Fixed: right-edge jitter** during the form transition (DWM compositing)
- **Fixed: keyboard guard not updating** on deploy (file-lock race)
- Faster expansion (~230 ms)

Smoke 24/24, unit tests 321.

### [v2.9.1](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.9.1) — named OCIO config in Nuke, LUT path fix
The injected Nuke config got a readable name in Project Settings (e.g. `…/nuke/configs/ACES 1.2.ocio`) and LUT-based colorspaces now work from variants and config copies (`search_path` is absolutized). Smoke 24/24, unit tests 317.
