# Show This PC on the desktop

Adds the This PC icon to the desktop.

**Español:** Mostrar «Este equipo» en el escritorio. Añade el icono de «Este equipo» al escritorio.

- Id: `explorer.this-pc-desktop`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: no
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/client-management/mdm/policy-csp-admx-desktop>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel\{20D04FE0-3AEA-1069-A2D8-08002B30309D}` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel\{20D04FE0-3AEA-1069-A2D8-08002B30309D}`
