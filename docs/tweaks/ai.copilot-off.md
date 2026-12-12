# Turn off Windows Copilot

Turns off the Copilot built into Windows 11 23H2. On newer versions, remove the Copilot app.

**Español:** Desactivar Windows Copilot. Desactiva el Copilot integrado de Windows 11 23H2. En versiones nuevas, quita la app Copilot.

- Id: `ai.copilot-off`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: yes
- Minimum Windows build: 22621
- Source: <https://learn.microsoft.com/windows/client-management/manage-windows-copilot>

## What it changes

- `HKCU\Software\Policies\Microsoft\Windows\WindowsCopilot\TurnOffWindowsCopilot` = `1` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKCU\Software\Policies\Microsoft\Windows\WindowsCopilot\TurnOffWindowsCopilot`
