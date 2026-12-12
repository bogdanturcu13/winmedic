# Do not share updates with other PCs

Windows Update downloads only from Microsoft and does not upload to other PCs.

**Español:** No compartir actualizaciones con otros equipos. Windows Update descarga solo de Microsoft y no sube datos a otros equipos.

- Id: `privacy.update-sharing`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/deployment/do/waas-delivery-optimization-reference>

## What it changes

- `HKLM\Software\Policies\Microsoft\Windows\DeliveryOptimization\DODownloadMode` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKLM\Software\Policies\Microsoft\Windows\DeliveryOptimization\DODownloadMode`
