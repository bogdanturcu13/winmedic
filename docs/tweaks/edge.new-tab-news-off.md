# No news on Edge's new tab page

New tabs show search and your shortcuts, without the news feed. Edge then says it is managed by your organization.

**Español:** Sin noticias en la pestaña nueva de Edge. Las pestañas nuevas muestran la búsqueda y tus accesos, sin noticias. Edge indicará que lo administra tu organización.

- Id: `edge.new-tab-news-off`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/deployedge/microsoft-edge-policies>

## What it changes

- `HKLM\Software\Policies\Microsoft\Edge\NewTabPageContentEnabled` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKLM\Software\Policies\Microsoft\Edge\NewTabPageContentEnabled`
