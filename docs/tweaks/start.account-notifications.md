# Remove Microsoft account notices in Start

Start stops showing reminders about your account and backups.

**Español:** Quitar avisos de la cuenta de Microsoft en Inicio. Inicio deja de mostrar recordatorios de tu cuenta y copias de seguridad.

- Id: `start.account-notifications`
- Risk: 1 of 3
- Restart: explorer
- Documented by Microsoft: no
- Minimum Windows build: 22621
- Source: <https://learn.microsoft.com/windows/client-management/mdm/policy-csp-start>

## What it changes

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\Start_AccountNotifications` = `0` (dword)

## How to undo it

WinMedic saves the previous values and puts them back. Without them, it sets the Windows defaults:

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\Start_AccountNotifications` = `1` (dword)
