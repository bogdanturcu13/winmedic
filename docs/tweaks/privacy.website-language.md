# Hide your language list from websites

Websites no longer get your language list to tailor content.

**Español:** Ocultar tu lista de idiomas a las webs. Las webs dejan de recibir tu lista de idiomas para personalizar contenido.

- Id: `privacy.website-language`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services>

## What it changes

- `HKCU\Control Panel\International\User Profile\HttpAcceptLanguageOptOut` = `1` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKCU\Control Panel\International\User Profile\HttpAcceptLanguageOptOut`
