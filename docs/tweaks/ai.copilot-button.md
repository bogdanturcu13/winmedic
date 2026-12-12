# Remove the Copilot button from the taskbar

The taskbar no longer shows the Copilot icon.

**Español:** Quitar el botón de Copilot de la barra de tareas. La barra de tareas deja de mostrar el icono de Copilot.

- Id: `ai.copilot-button`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: no
- Minimum Windows build: 22621
- Source: <https://learn.microsoft.com/windows/client-management/manage-windows-copilot>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\ShowCopilotButton` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\ShowCopilotButton` = `1` (dword)
