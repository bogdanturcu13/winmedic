# Turn off Windows Error Reporting

Windows stops sending reports when an app crashes.

**Español:** Desactivar el informe de errores de Windows. Windows deja de enviar informes cuando una app falla.

- Id: `privacy.service-wersvc`
- Risk: 2 of 3
- Restart: reboot
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows-server/security/windows-services/security-guidelines-for-disabling-system-services-in-windows-server>

## What it changes

- Service `WerSvc` start type 4

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Service `WerSvc` start type 3
