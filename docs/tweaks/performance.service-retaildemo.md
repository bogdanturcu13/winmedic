# Turn off the retail demo service

Only used by PCs on display in shops.

**Español:** Desactivar el servicio de demostración en tienda. Solo lo usan los PC expuestos en tiendas.

- Id: `performance.service-retaildemo`
- Risk: 2 of 3
- Restart: reboot
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows-server/security/windows-services/security-guidelines-for-disabling-system-services-in-windows-server>

## What it changes

- Service `RetailDemo` start type 4

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Service `RetailDemo` start type 3
