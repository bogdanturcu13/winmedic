# No recommendations or offers from Edge

Edge stops showing notifications that promote its features. Edge then says it is managed by your organization.

**Español:** Sin recomendaciones ni ofertas de Edge. Edge deja de mostrar avisos que promocionan sus funciones. Edge indicará que lo administra tu organización.

- Id: `edge.recommendations-off`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/deployedge/microsoft-edge-policies>

## What it changes

- `HKLM\Software\Policies\Microsoft\Edge\ShowRecommendationsEnabled` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKLM\Software\Policies\Microsoft\Edge\ShowRecommendationsEnabled`
