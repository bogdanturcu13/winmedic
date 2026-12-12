# Turn off the WAP push message service

Used by telemetry; normal use is not affected.

**Español:** Desactivar el servicio de mensajes WAP Push. Lo usa la telemetría; el uso normal no se ve afectado.

- Id: `privacy.service-dmwappushservice`
- Risk: 2 of 3
- Restart: reboot
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows-server/security/windows-services/security-guidelines-for-disabling-system-services-in-windows-server>

## What it changes

- Service `dmwappushservice` start type 4

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Service `dmwappushservice` start type 3
