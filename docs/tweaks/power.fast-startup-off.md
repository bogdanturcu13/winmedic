# Turn off Fast Startup

Shutting down is a full shutdown; avoids driver and dual-boot problems. Startup takes a bit longer.

**Español:** Desactivar el inicio rápido. Apagar pasa a ser un apagado completo; evita problemas con drivers y arranque dual. Arranca algo más lento.

- Id: `power.fast-startup-off`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/troubleshoot/windows-client/setup-upgrade-and-drivers/disable-and-re-enable-hibernation>

## What it changes

- `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Power\HiberbootEnabled` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Power\HiberbootEnabled` = `1` (dword)
