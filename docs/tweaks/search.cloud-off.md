# Do not search your Microsoft account

Search stops showing content from OneDrive, Outlook and Bing.

**Español:** No buscar en tu cuenta de Microsoft. La búsqueda deja de mostrar contenido de OneDrive, Outlook y Bing.

- Id: `search.cloud-off`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: no
- Minimum Windows build: 19041
- Source: <https://learn.microsoft.com/windows/client-management/mdm/policy-csp-search>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\SearchSettings\IsMSACloudSearchEnabled` = `0` (dword)
- `HKCU\Software\Microsoft\Windows\CurrentVersion\SearchSettings\IsAADCloudSearchEnabled` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Software\Microsoft\Windows\CurrentVersion\SearchSettings\IsMSACloudSearchEnabled` = `1` (dword)
- `HKCU\Software\Microsoft\Windows\CurrentVersion\SearchSettings\IsAADCloudSearchEnabled` = `1` (dword)
