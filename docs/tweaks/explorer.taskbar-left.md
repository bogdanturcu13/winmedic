# Align the taskbar to the left

Start and the apps move to the left, as in Windows 10.

**Español:** Alinear la barra de tareas a la izquierda. Inicio y las apps pasan a la izquierda, como en Windows 10.

- Id: `explorer.taskbar-left`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: no
- Minimum Windows build: 22000
- Source: <https://learn.microsoft.com/windows/configuration/taskbar/>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\TaskbarAl` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\TaskbarAl` = `1` (dword)
