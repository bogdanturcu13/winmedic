# Add "End task" to the taskbar

Close a frozen app by right-clicking its icon.

**Español:** Añadir «Finalizar tarea» a la barra de tareas. Cierra una app colgada con clic derecho en su icono.

- Id: `explorer.end-task`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: no
- Minimum Windows build: 22631
- Source: <https://learn.microsoft.com/windows/configuration/taskbar/>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\TaskbarDeveloperSettings\TaskbarEndTask` = `1` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\TaskbarDeveloperSettings\TaskbarEndTask`
