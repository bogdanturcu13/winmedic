# Open File Explorer in This PC

Opens your drives instead of Home.

**Español:** Abrir el Explorador en «Este equipo». Abre tus unidades en vez de Inicio.

- Id: `explorer.open-this-pc`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: no
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/client-management/mdm/policy-csp-fileexplorer>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\LaunchTo` = `1` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\LaunchTo`
