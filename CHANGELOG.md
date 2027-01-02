# Changelog

## 1.0.0 (2027-01-02)

- **Undo when uninstalling.** The uninstaller asks whether to put back every Windows setting WinMedic changed, with the values from before its first change. `winmedic-cli tweaks undo-all` does the same.
- **Installs in Program Files**, so other programs cannot change it. It asks for administrator rights. Updating from 0.12 moves it there and keeps your settings, history and desktop shortcut.
- **The catalog is read from inside the app**, not from a folder on disk, and an edited history file cannot make WinMedic write anything else.
- **Error log** in `%LocalAppData%\WinMedic\errors.log`. It stays on your PC. If WinMedic fails while opening, it now closes instead of staying in the background.
- **Space is now called Storage**, and it opens on the disk analysis.
- Every change is tested by installing, updating and uninstalling WinMedic on a real Windows.

## 0.12.1 (2026-12-31)

- Logos for the programs in the catalog.

## 0.12.0 (2026-12-31)

- Diagnosis in phases, a simpler interface and less memory.

## 0.11.0 (2026-12-20)

- Automatic PC check, Games page, light and dark mode for every theme, language and theme changes at once, and self-update.

Earlier versions are in [Releases](https://github.com/bogdanturcu13/winmedic/releases).
