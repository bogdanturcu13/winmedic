# Turn off background game recording

Frees some performance; "Record what happened" in Game Bar stops working.

**Español:** Desactivar la grabación de juegos en segundo plano. Libera algo de rendimiento; «Grabar lo último» de Game Bar deja de funcionar.

- Id: `gaming.background-recording-off`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: no
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/client-management/mdm/policy-csp-admx-gamedvr>

## What it changes

- `HKCU\System\GameConfigStore\GameDVR_Enabled` = `0` (dword)
- `HKCU\Software\Microsoft\Windows\CurrentVersion\GameDVR\AppCaptureEnabled` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\System\GameConfigStore\GameDVR_Enabled` = `1` (dword)
- Delete `HKCU\Software\Microsoft\Windows\CurrentVersion\GameDVR\AppCaptureEnabled`
