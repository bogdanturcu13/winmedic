# Stop Store apps running in the background

Saves resources, but some apps stop sending notifications.

**Español:** Impedir que las apps de la Store funcionen en segundo plano. Ahorra recursos, pero algunas apps dejan de enviar notificaciones.

- Id: `performance.background-apps-off`
- Risk: 2 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/windows/client-management/mdm/policy-csp-privacy>

## What it changes

- `HKLM\Software\Policies\Microsoft\Windows\AppPrivacy\LetAppsRunInBackground` = `2` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- Delete `HKLM\Software\Policies\Microsoft\Windows\AppPrivacy\LetAppsRunInBackground`
