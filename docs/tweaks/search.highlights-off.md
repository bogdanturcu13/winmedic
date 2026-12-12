# Remove search highlights

No pictures or daily topics in search.

**Español:** Quitar los destacados de búsqueda. Sin imágenes ni temas del día en la búsqueda.

- Id: `search.highlights-off`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: no
- Minimum Windows build: 19041
- Source: <https://learn.microsoft.com/windows/client-management/mdm/policy-csp-search>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\SearchSettings\IsDynamicSearchBoxEnabled` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Software\Microsoft\Windows\CurrentVersion\SearchSettings\IsDynamicSearchBoxEnabled` = `1` (dword)
