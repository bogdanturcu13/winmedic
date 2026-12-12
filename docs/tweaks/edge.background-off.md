# Close Edge completely when you close it

Edge stops running in the background after its last window closes. Edge then says it is managed by your organization.

**Español:** Cerrar Edge del todo al cerrarlo. Edge deja de seguir funcionando en segundo plano al cerrar su última ventana. Edge indicará que lo administra tu organización.

- Id: `edge.background-off`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/deployedge/microsoft-edge-policies>

## What it changes

- `HKLM\Software\Policies\Microsoft\Edge\BackgroundModeEnabled` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKLM\Software\Policies\Microsoft\Edge\BackgroundModeEnabled`
