# Turn off the Fax service

Only needed to send or receive faxes from the PC.

**Español:** Desactivar el servicio de fax. Solo hace falta para enviar o recibir faxes desde el PC.

- Id: `performance.service-fax`
- Risk: 2 of 3
- Restart: reboot
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows-server/security/windows-services/security-guidelines-for-disabling-system-services-in-windows-server>

## What it changes

- Service `Fax` start type 4

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Service `Fax` start type 3
