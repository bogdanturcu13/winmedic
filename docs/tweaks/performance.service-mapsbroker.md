# Turn off the downloaded maps manager

Only the Maps app needs it for offline maps.

**Español:** Desactivar el gestor de mapas descargados. Solo lo necesita la app Mapas para los mapas sin conexión.

- Id: `performance.service-mapsbroker`
- Risk: 2 of 3
- Restart: reboot
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows-server/security/windows-services/security-guidelines-for-disabling-system-services-in-windows-server>

## What it changes

- Service `MapsBroker` start type 4

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Service `MapsBroker` start type 2
