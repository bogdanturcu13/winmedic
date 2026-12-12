# No tips and ads based on your diagnostic data

Microsoft stops using diagnostic data to personalise tips and offers.

**Español:** Sin consejos ni anuncios basados en tus datos de diagnóstico. Microsoft deja de usar tus datos de diagnóstico para personalizar consejos y ofertas.

- Id: `privacy.tailored-experiences`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 15063
- Source: <https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services>

## What it changes

- `HKCU\Software\Policies\Microsoft\Windows\CloudContent\DisableTailoredExperiencesWithDiagnosticData` = `1` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKCU\Software\Policies\Microsoft\Windows\CloudContent\DisableTailoredExperiencesWithDiagnosticData`
