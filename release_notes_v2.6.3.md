# FLOMASTER v2.6.3

Customizable hotkey, in-app project folder browser, draggable project roots.

- **Customizable global hotkey** — the hotkey is no longer locked to Ctrl+Alt+F. A recorder button next to the *Global hotkey* checkbox (widget Settings and the dashboard's BEHAVIOUR): click it, press the combination you want, Esc cancels. Any letter, digit or F1–F12 with at least one modifier (Ctrl/Alt/Shift/Win); the label always shows the current combination. The choice travels with Settings Export and the sync folder; a broken value in the config silently falls back to the default. Fixed along the way: the *Hotkey → dashboard* checkbox in the dashboard now truly reads and writes the setting
- **Project folder browser** — "+" in PROJECTS (dashboard) opens a built-in folder browser, so adding projects no longer means a round-trip through Windows Explorer. Drives and folders are navigable inside FLOMASTER; folders containing a DCC project file (searched up to three levels deep) carry an extension badge (`blend`, `hip`, `ma`, `nk`…), and the project files themselves are listed as rows — click opens the file in the right DCC, the row's "+" adds its parent folder to the roots without entering it. Name filter, a "project folders only" mode, an editable path box (type a path, press Enter) and Backspace/↑ to go up. Adding a folder selects it immediately
- **Drag-and-drop root order** — the PROJECTS root chips can be reordered by dragging: a ghost of the chip follows the cursor while the others glide aside with animation; the order persists in the config and travels with the sync folder. A short click still selects, right-click still removes

Smoke 21/21, unit tests 179.
