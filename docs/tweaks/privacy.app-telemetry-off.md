# Turn off application telemetry

Windows stops collecting how apps use its components.

**Español:** Desactivar la telemetría de aplicaciones. Windows deja de recopilar cómo usan las apps sus componentes.

- Id: `privacy.app-telemetry-off`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/client-management/mdm/policy-csp-admx-appcompat>

## What it changes

- `HKLM\Software\Policies\Microsoft\Windows\AppCompat\AITEnable` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKLM\Software\Policies\Microsoft\Windows\AppCompat\AITEnable`
