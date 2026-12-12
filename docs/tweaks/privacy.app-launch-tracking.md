# Do not track the apps you open

Start and search stop showing your most used apps.

**Español:** No registrar las apps que abres. Inicio y la búsqueda dejan de mostrar tus apps más usadas.

- Id: `privacy.app-launch-tracking`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\Start_TrackProgs` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\Start_TrackProgs` = `1` (dword)
