# Turn off Edge startup boost

Edge stops loading in the background when Windows starts. Edge then says it is managed by your organization.

**Español:** Desactivar el arranque acelerado de Edge. Edge deja de cargarse en segundo plano al iniciar Windows. Edge indicará que lo administra tu organización.

- Id: `edge.startup-boost-off`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/deployedge/microsoft-edge-policies>

## What it changes

- `HKLM\Software\Policies\Microsoft\Edge\StartupBoostEnabled` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKLM\Software\Policies\Microsoft\Edge\StartupBoostEnabled`
