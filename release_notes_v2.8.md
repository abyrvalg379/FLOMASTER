# FLOMASTER v2.8 — project/shot context, env tables, custom theme editor

- **Project / shot context** — right-click a project root → Env…: environment variables apply to every file launched inside the root; tokens `%PROJECT_ROOT%`, `%FILE%`, `%FILE_DIR%` expand in values and command arguments
- **Env tables for profiles** — KEY=VALUE rows with a "+ Add" button and `.env` import; the Houdini-style `&` append convention still works
- **Custom theme editor** — Settings → Profiles & color → Edit custom theme…: Windows color picker, hex fields, live preview, basedOn inheritance; saved and applied immediately
- **Built-in configs as default** — ACES 1.3 / 2.0 Studio can now be the default OCIO and live in profiles (tray and CLI launches included)
- **Right-click everywhere in PROJECTS** — root chips: color config / env / reveal / remove; file rows: Open / Reveal in Explorer
- **Durable config store** — atomic saves, a rolling `launcher_config.json.bak` and automatic recovery if the file is ever corrupted

Manuals (RU + EN, DOCX/PDF) are attached below. Smoke 24/24, unit tests 273.
