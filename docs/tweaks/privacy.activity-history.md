# Turn off activity history

Windows stops recording and uploading the apps and files you use.

**Español:** Desactivar el historial de actividad. Windows deja de guardar y enviar la lista de apps y archivos que usas.

- Id: `privacy.activity-history`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 17134
- Source: <https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services>

## What it changes

- `HKLM\Software\Policies\Microsoft\Windows\System\PublishUserActivities` = `0` (dword)
- `HKLM\Software\Policies\Microsoft\Windows\System\UploadUserActivities` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKLM\Software\Policies\Microsoft\Windows\System\PublishUserActivities`
- Delete `HKLM\Software\Policies\Microsoft\Windows\System\UploadUserActivities`
