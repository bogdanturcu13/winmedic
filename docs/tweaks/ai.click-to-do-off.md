# Turn off Click to Do

Turns off the AI actions on what is on your screen (Copilot+ PCs).

**Español:** Desactivar Click to Do. Desactiva las acciones con IA sobre lo que hay en pantalla (PC Copilot+).

- Id: `ai.click-to-do-off`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 26100
- Source: <https://learn.microsoft.com/windows/client-management/mdm/policy-csp-windowsai>

## What it changes

- `HKCU\Software\Policies\Microsoft\Windows\WindowsAI\DisableClickToDo` = `1` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKCU\Software\Policies\Microsoft\Windows\WindowsAI\DisableClickToDo`
