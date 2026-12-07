# FLOMASTER v2.9 — Nuke OCIO integration, Explorer & jumplist, power plan

- **Nuke OCIO integration** — the config now goes into Nuke's own color management (a plugin script via NUKE_PATH, no env lock): the config can be switched inside the session and your own NUKE_PATH survives; toggle in Settings, off = the old env-lock mode
- **Open in FLOMASTER** — a context-menu item in Explorer (8 project extensions) and `FLOMASTER.exe --open <file>` open a file with the full project context (root OCIO/env, tokens)
- **Taskbar jump list** — right-click the taskbar icon: pinned and recent project files plus one-click profile launches
- **NumLock on in DCC** — entering an application turns NumLock on (the same background guard as the auto EN layout)
- **Preflight checks** — file launches verify the project root, free disk space and the OCIO file; problems warn in the status bar
- **High performance power plan** — while a DCC is running the power scheme switches to High Performance and restores afterwards
- **Blender role defaults** — Blender presets self-heal `default_byte`/`texture_paint`/`matte_paint` → acescg, and file launches build role-override config variants too (previously only tile launches did)

Manuals (RU + EN, DOCX/PDF) are attached below. Smoke 24/24, unit tests 312.
