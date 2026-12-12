# Send only required diagnostic data

Windows sends only what it needs to stay secure and up to date.

**Español:** Enviar solo los datos de diagnóstico obligatorios. Windows envía solo lo necesario para mantenerse seguro y actualizado.

- Id: `privacy.telemetry-minimum`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/privacy/configure-windows-diagnostic-data-in-your-organization>

## What it changes

- `HKLM\Software\Policies\Microsoft\Windows\DataCollection\AllowTelemetry` = `1` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKLM\Software\Policies\Microsoft\Windows\DataCollection\AllowTelemetry`
