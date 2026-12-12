# Remove the Task View button

One icon less on the taskbar. Win+Tab still works.

**Español:** Quitar el botón Vista de tareas. Un icono menos en la barra de tareas. Win+Tab sigue funcionando.

- Id: `explorer.task-view-button`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: no
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/configuration/taskbar/>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\ShowTaskViewButton` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\ShowTaskViewButton` = `1` (dword)
