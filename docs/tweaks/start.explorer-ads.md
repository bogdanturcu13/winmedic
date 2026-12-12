# Remove OneDrive and Microsoft 365 ads in File Explorer

File Explorer stops showing offers at the top.

**Español:** Quitar anuncios de OneDrive y Microsoft 365 en el Explorador. El Explorador deja de mostrar ofertas en la parte superior.

- Id: `start.explorer-ads`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: no
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\ShowSyncProviderNotifications` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\ShowSyncProviderNotifications` = `1` (dword)
