# Turn off AI in Notepad

Removes Rewrite, Summarize and the other Copilot features from Notepad.

**Español:** Desactivar la IA del Bloc de notas. Quita Reescribir, Resumir y el resto de funciones de Copilot del Bloc de notas.

- Id: `ai.notepad-off`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: no
- Minimum Windows build: 22621
- Source: <https://github.com/Raphire/Win11Debloat>

## What it changes

- `HKLM\Software\Policies\WindowsNotepad\DisableAIFeatures` = `1` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKLM\Software\Policies\WindowsNotepad\DisableAIFeatures`
