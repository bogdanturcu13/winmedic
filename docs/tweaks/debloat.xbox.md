# Remove the Xbox app

Needed for PC Game Pass and some Microsoft games.

**Español:** Quitar la app Xbox. Necesaria para PC Game Pass y algunos juegos de Microsoft.

- Id: `debloat.xbox`
- Risk: 2 of 3
- Restart: none
- Documented by Microsoft: yes
- Minimum Windows build: 10240
- Source: <https://learn.microsoft.com/powershell/module/appx/remove-appxpackage>

## What it changes

- Uninstall the app `Microsoft.GamingApp` for the current user

## How to undo it

Reinstall it from the Microsoft Store (search for "Xbox").
