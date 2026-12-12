# Turn off the telemetry service (DiagTrack)

Stops sending diagnostic data from the next restart.

**Español:** Desactivar el servicio de telemetría (DiagTrack). Deja de enviar datos de diagnóstico desde el próximo reinicio.

- Id: `privacy.service-diagtrack`
- Risk: 2 of 3
- Restart: reboot
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows-server/security/windows-services/security-guidelines-for-disabling-system-services-in-windows-server>

## What it changes

- Service `DiagTrack` start type 4

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Service `DiagTrack` start type 2
