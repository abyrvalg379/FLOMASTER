## FLOMASTER v2.7.2

**Download `FLOMASTER_v2.7.2.zip`** — it contains everything (launcher + OCIO config). Unpack the whole folder and run `install_flomaster.ps1` (right-click → Run with PowerShell) for a Program Files install, or run `FLOMASTER.exe` from the folder.

- **Compact widget as the primary form** — the launcher is a compact strip at the right screen edge; **Expand to dashboard** slides it out to the full dashboard and back. Two fixed forms (no edge-resize): compact width and the dashboard
- **Smooth expand/collapse** — the window slides out into the free space (system slide animation); content is prepared before the move, so tiles don't jump
- **Search + running chips** — a search field with chips of running apps in the same row (chips wrap below on narrow widths)
- **Version groups in PROJECTS** — `name_v012.blend (+11)` rows group file versions (pinned file wins as the main one) + a **Resume** chip to get back to your last launch
- **Per-profile env vars & per-project OCIO** — profiles can expand env vars (`KEY=VALUE&`), project roots can override the color config (switches on project open)
- **Adaptive dashboard** — three columns on wide screens, accordion on narrow ones

Manuals (RU + EN, DOCX/PDF) are attached below. Smoke 24/24, unit tests 254.
