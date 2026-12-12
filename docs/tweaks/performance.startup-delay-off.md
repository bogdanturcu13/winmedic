# No delay for startup programs

Startup programs launch right after signing in instead of a few seconds later.

**Español:** Sin espera para los programas de inicio. Los programas de inicio arrancan nada más iniciar sesión, sin esperar unos segundos.

- Id: `performance.startup-delay-off`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: no
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/win32/setupapi/run-and-runonce-registry-keys>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize\StartupDelayInMSec` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize\StartupDelayInMSec`
