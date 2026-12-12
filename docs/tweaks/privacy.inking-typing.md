# Stop sending typing and handwriting samples

Windows stops sending typing and inking data to improve its services.

**Español:** No enviar muestras de lo que escribes. Windows deja de enviar datos del teclado y el lápiz para mejorar sus servicios.

- Id: `privacy.inking-typing`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services>

## What it changes

- `HKCU\Software\Microsoft\Input\TIPC\Enabled` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Software\Microsoft\Input\TIPC\Enabled` = `1` (dword)
