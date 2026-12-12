# Show hidden files

Shows files and folders that Windows hides.

**Español:** Mostrar archivos ocultos. Muestra los archivos y carpetas que Windows oculta.

- Id: `explorer.show-hidden`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/client-management/mdm/policy-csp-fileexplorer>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\Hidden` = `1` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\Hidden` = `2` (dword)
