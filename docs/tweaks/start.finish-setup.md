# Stop the "finish setting up" screen

Windows stops asking you to set up Microsoft services after updates.

**Español:** Quitar la pantalla «Terminemos de configurar». Windows deja de pedirte que configures servicios de Microsoft tras actualizar.

- Id: `start.finish-setup`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: no
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement\ScoobeSystemSettingEnabled` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKCU\Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement\ScoobeSystemSettingEnabled`
