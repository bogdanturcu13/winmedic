# Only a search icon on the taskbar

Replaces the search box with an icon and frees space on the taskbar.

**Español:** Solo el icono de búsqueda en la barra de tareas. Cambia el cuadro de búsqueda por un icono y deja más sitio en la barra de tareas.

- Id: `explorer.search-icon`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: no
- Minimum Windows build: 22000
- Source: <https://learn.microsoft.com/windows/configuration/taskbar/>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Search\SearchboxTaskbarMode` = `1` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Search\SearchboxTaskbarMode` = `2` (dword)
