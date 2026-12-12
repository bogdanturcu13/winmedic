# Do not install drivers from Windows Update

Useful if Windows Update replaces a driver that works. You update drivers yourself.

**Español:** No instalar drivers desde Windows Update. Útil si Windows Update cambia un driver que funciona bien. Los drivers los actualizas tú.

- Id: `update.no-drivers`
- Risk: 2 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/client-management/mdm/policy-csp-update>

## What it changes

- `HKLM\Software\Policies\Microsoft\Windows\WindowsUpdate\ExcludeWUDriversInQualityUpdate` = `1` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKLM\Software\Policies\Microsoft\Windows\WindowsUpdate\ExcludeWUDriversInQualityUpdate`
