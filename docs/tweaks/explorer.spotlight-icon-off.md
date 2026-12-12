# Remove «Learn about this picture» from the desktop

Hides the icon Windows Spotlight adds to the desktop.

**Español:** Quitar «Más información sobre esta imagen» del escritorio. Oculta el icono que Windows destacado pone en el escritorio.

- Id: `explorer.spotlight-icon-off`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: no
- Minimum Windows build: 22621
- Source: <https://learn.microsoft.com/windows/configuration/windows-spotlight>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel\{2cc5ca98-6485-489a-920e-b3e88a6ccce3}` = `1` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel\{2cc5ca98-6485-489a-920e-b3e88a6ccce3}`
