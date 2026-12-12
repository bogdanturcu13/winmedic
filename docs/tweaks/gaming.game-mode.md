# Turn on Game Mode

Windows prioritises the game and pauses update installs while you play.

**Español:** Activar el modo de juego. Windows prioriza el juego y no instala actualizaciones mientras juegas.

- Id: `gaming.game-mode`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: no
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services>

## What it changes

- `HKCU\Software\Microsoft\GameBar\AutoGameModeEnabled` = `1` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKCU\Software\Microsoft\GameBar\AutoGameModeEnabled`
