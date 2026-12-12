# Hide the Edge sidebar and its Copilot button

Removes the panel on the right of Edge, including Copilot. Edge then says it is managed by your organization.

**Español:** Ocultar la barra lateral de Edge y su botón de Copilot. Quita el panel de la derecha de Edge, Copilot incluido. Edge indicará que lo administra tu organización.

- Id: `edge.sidebar-off`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/deployedge/microsoft-edge-policies>

## What it changes

- `HKLM\Software\Policies\Microsoft\Edge\HubsSidebarEnabled` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKLM\Software\Policies\Microsoft\Edge\HubsSidebarEnabled`
