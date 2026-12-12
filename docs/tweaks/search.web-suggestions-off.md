# Remove Bing results from Windows search

Search in Start looks only on your PC.

**Español:** Quitar los resultados de Bing de la búsqueda. La búsqueda del menú Inicio busca solo en tu PC.

- Id: `search.web-suggestions-off`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: yes
- Minimum Windows build: 19041
- Source: <https://learn.microsoft.com/windows/client-management/mdm/policy-csp-search>

## What it changes

- `HKCU\Software\Policies\Microsoft\Windows\Explorer\DisableSearchBoxSuggestions` = `1` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKCU\Software\Policies\Microsoft\Windows\Explorer\DisableSearchBoxSuggestions`
