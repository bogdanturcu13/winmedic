# Stop feedback requests

Windows stops asking what you think of it.

**Español:** No pedir opiniones. Windows deja de preguntarte qué te parece.

- Id: `privacy.feedback-requests`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services>

## What it changes

- `HKCU\Software\Microsoft\Siuf\Rules\NumberOfSIUFInPeriod` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKCU\Software\Microsoft\Siuf\Rules\NumberOfSIUFInPeriod`
