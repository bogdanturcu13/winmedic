# Turn off the advertising ID

Apps can no longer use it to show you personalised ads.

**Español:** Desactivar el ID de publicidad. Las apps no pueden usarlo para mostrarte anuncios personalizados.

- Id: `privacy.advertising-id`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo\Enabled` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo\Enabled` = `1` (dword)
