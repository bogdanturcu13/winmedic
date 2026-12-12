# Leave the Customer Experience Improvement Program

Windows stops sending usage statistics for this program.

**Español:** Salir del programa para la mejora de la experiencia. Windows deja de enviar estadísticas de uso para este programa.

- Id: `privacy.ceip-off`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services>

## What it changes

- `HKLM\Software\Policies\Microsoft\SQMClient\Windows\CEIPEnable` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKLM\Software\Policies\Microsoft\SQMClient\Windows\CEIPEnable`
