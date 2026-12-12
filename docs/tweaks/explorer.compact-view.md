# Compact view in File Explorer

Less space between files, as in Windows 10.

**Español:** Vista compacta en el Explorador. Menos espacio entre archivos, como en Windows 10.

- Id: `explorer.compact-view`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: no
- Minimum Windows build: 22000
- Source: <https://learn.microsoft.com/windows/client-management/mdm/policy-csp-fileexplorer>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\UseCompactMode` = `1` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\UseCompactMode` = `0` (dword)
