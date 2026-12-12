# Classic right-click menu

Right-click shows every option, without "Show more options".

**Español:** Menú contextual clásico. El clic derecho muestra todas las opciones, sin «Mostrar más opciones».

- Id: `explorer.classic-context-menu`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: no
- Minimum Windows build: 22000
- Source: <https://learn.microsoft.com/windows/apps/design/shell/context-menus>

## What it changes

- `HKCU\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32\(default)` = `` (string)

## How to undo it

- Delete key `HKCU\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}`
