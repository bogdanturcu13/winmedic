# Hide recent files in File Explorer

Home stops listing the files and folders you used.

**Español:** No mostrar archivos recientes en el Explorador. Inicio deja de listar los archivos y carpetas que has usado.

- Id: `explorer.recent-files-off`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: no
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/client-management/mdm/policy-csp-fileexplorer>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\ShowRecent` = `0` (dword)
- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\ShowFrequent` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\ShowRecent` = `1` (dword)
- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\ShowFrequent` = `1` (dword)
