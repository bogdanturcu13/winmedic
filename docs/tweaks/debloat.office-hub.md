# Remove Microsoft 365 (Office) hub

Launcher that promotes Microsoft 365. Office apps are not affected.

**Español:** Quitar Microsoft 365 (Office). Lanzador que promociona Microsoft 365. No afecta a Word ni Excel instalados.

- Id: `debloat.office-hub`
- Risk: 1 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/powershell/module/appx/remove-appxpackage>

## What it changes

- Uninstall the app `Microsoft.MicrosoftOfficeHub` for the current user

## How to undo it

Reinstall it from the Microsoft Store (search for "Microsoft 365").
