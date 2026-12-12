# Skip Edge's welcome screens

Edge opens straight away instead of asking you to set it up and import data. Edge then says it is managed by your organization.

**Español:** Saltar las pantallas de bienvenida de Edge. Edge se abre directamente en lugar de pedirte que lo configures e importes datos. Edge indicará que lo administra tu organización.

- Id: `edge.first-run-off`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/deployedge/microsoft-edge-policies>

## What it changes

- `HKLM\Software\Policies\Microsoft\Edge\HideFirstRunExperience` = `1` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKLM\Software\Policies\Microsoft\Edge\HideFirstRunExperience`
