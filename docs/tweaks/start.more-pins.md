# More pinned apps in Start

Start shows more pinned apps and fewer recommendations.

**Español:** Más apps ancladas en Inicio. Inicio muestra más apps ancladas y menos recomendaciones.

- Id: `start.more-pins`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: no
- Minimum Windows build: 22621
- Source: <https://learn.microsoft.com/windows/client-management/mdm/policy-csp-start>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\Start_Layout` = `1` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\Start_Layout`
