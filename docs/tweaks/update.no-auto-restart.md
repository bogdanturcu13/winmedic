# No automatic restarts while you are signed in

Windows waits for you to restart to finish updates.

**Español:** Sin reinicios automáticos con la sesión iniciada. Windows espera a que reinicies tú para terminar las actualizaciones.

- Id: `update.no-auto-restart`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/client-management/mdm/policy-csp-update>

## What it changes

- `HKLM\Software\Policies\Microsoft\Windows\WindowsUpdate\AU\NoAutoRebootWithLoggedOnUsers` = `1` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKLM\Software\Policies\Microsoft\Windows\WindowsUpdate\AU\NoAutoRebootWithLoggedOnUsers`
