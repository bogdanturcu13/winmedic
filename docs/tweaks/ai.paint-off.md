# Turn off AI in Paint

Removes Cocreator, Generative fill and Image Creator from Paint.

**Español:** Desactivar la IA de Paint. Quita Cocreator, el relleno generativo y Image Creator de Paint.

- Id: `ai.paint-off`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 22621
- Source: <https://learn.microsoft.com/windows/client-management/mdm/policy-csp-windowsai>

## What it changes

- `HKLM\Software\Microsoft\Windows\CurrentVersion\Policies\Paint\DisableCocreator` = `1` (dword)
- `HKLM\Software\Microsoft\Windows\CurrentVersion\Policies\Paint\DisableGenerativeFill` = `1` (dword)
- `HKLM\Software\Microsoft\Windows\CurrentVersion\Policies\Paint\DisableImageCreator` = `1` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKLM\Software\Microsoft\Windows\CurrentVersion\Policies\Paint\DisableCocreator`
- Delete `HKLM\Software\Microsoft\Windows\CurrentVersion\Policies\Paint\DisableGenerativeFill`
- Delete `HKLM\Software\Microsoft\Windows\CurrentVersion\Policies\Paint\DisableImageCreator`
