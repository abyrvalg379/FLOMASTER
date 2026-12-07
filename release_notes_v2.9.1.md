# FLOMASTER v2.9.1 — named OCIO config in Nuke, LUT paths in variants

- **Named OCIO config in Nuke** — the injected config now lives at `%APPDATA%\FLOMASTER\nuke\configs\<name>.ocio`, so Project Settings → Color shows exactly which config FLOMASTER set (e.g. `…/nuke/configs/ACES 1.2.ocio`)
- **LUT paths in config copies and variants** — `search_path` is absolutized, so LUT-based colorspaces work from variants and the Nuke copy (previously only matrix colorspaces were reliable outside the ocio folder)

Manuals (RU + EN, DOCX/PDF) are attached below. Smoke 24/24, unit tests 317.
