# Turn off Recall snapshots

Windows stops saving snapshots of your screen.

**Español:** Desactivar las capturas de Recall. Windows deja de guardar capturas de tu pantalla.

- Id: `ai.recall-snapshots-off`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 26100
- Source: <https://learn.microsoft.com/windows/client-management/mdm/policy-csp-windowsai>

## What it changes

- `HKCU\Software\Policies\Microsoft\Windows\WindowsAI\DisableAIDataAnalysis` = `1` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKCU\Software\Policies\Microsoft\Windows\WindowsAI\DisableAIDataAnalysis`
