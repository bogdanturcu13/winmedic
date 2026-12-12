# No online tips in Settings

Settings stops downloading tips and help videos.

**Español:** Sin consejos en línea en Configuración. Configuración deja de descargar consejos y vídeos de ayuda.

- Id: `start.online-tips-off`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 16299
- Source: <https://learn.microsoft.com/windows/client-management/mdm/policy-csp-settings>

## What it changes

- `HKLM\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer\AllowOnlineTips` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKLM\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer\AllowOnlineTips`
